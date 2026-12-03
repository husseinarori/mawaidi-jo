using System.Text;
using System.Threading.RateLimiting;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "MawaidiClinics.Api", Version = "v1" });
    c.CustomSchemaIds(type => type.FullName?.Replace("+", "."));
});

var jwtKey = builder.Configuration["Jwt:Key"] ?? "MawaidiJordan_SuperSecret_SigningKey_2026_ChangeInProd!";
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = "MawaidiClinics.Api",
            ValidAudiences = new[] { "MawaidiClinicPortal", "MawaidiPatientApp" },
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var key = context.Connection.RemoteIpAddress?.ToString() ?? "global";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 120,
            Window = TimeSpan.FromMinutes(1),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 20
        });
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                       ?? "Data Source=mawaidi_clinics.db";

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddHttpClient("ClinicWebhookClient");
builder.Services.AddSingleton<IWebhookQueue, InMemoryWebhookQueue>();
builder.Services.AddHostedService<WebhookBackgroundWorker>();
builder.Services.AddScoped<ISlotEngineService, SlotEngineService>();
builder.Services.AddScoped<IBookingLifecycleService, BookingLifecycleService>();
builder.Services.AddScoped<IWebhookDispatcherService, WebhookDispatcherService>();
builder.Services.AddScoped<IPatientNotificationService, PatientNotificationService>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await AppDbContext.SeedAsync(db);
    await db.Database.ExecuteSqlRawAsync(@"
        CREATE TABLE IF NOT EXISTS AppointmentStatusHistories (
            Id INTEGER NOT NULL CONSTRAINT PK_AppointmentStatusHistories PRIMARY KEY AUTOINCREMENT,
            AppointmentId INTEGER NOT NULL,
            PreviousStatus INTEGER NOT NULL,
            NewStatus INTEGER NOT NULL,
            ChangedBy TEXT NOT NULL,
            ChangedAt TEXT NOT NULL,
            Reason TEXT NULL,
            Notes TEXT NULL,
            CONSTRAINT FK_AppointmentStatusHistories_Appointments_AppointmentId FOREIGN KEY (AppointmentId) REFERENCES Appointments (Id) ON DELETE CASCADE
        );
        CREATE INDEX IF NOT EXISTS IX_AppointmentStatusHistories_AppointmentId_ChangedAt ON AppointmentStatusHistories (AppointmentId, ChangedAt);
        CREATE TABLE IF NOT EXISTS PatientAccounts (
            Id INTEGER NOT NULL CONSTRAINT PK_PatientAccounts PRIMARY KEY AUTOINCREMENT,
            FullName TEXT NOT NULL,
            Phone TEXT NOT NULL,
            Email TEXT NULL,
            PasswordHash TEXT NOT NULL,
            PreferredLanguage TEXT NOT NULL DEFAULT 'ar',
            NotificationsEnabled INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL,
            UpdatedAt TEXT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_PatientAccounts_Phone ON PatientAccounts (Phone);
        CREATE TABLE IF NOT EXISTS PatientFavorites (
            Id INTEGER NOT NULL CONSTRAINT PK_PatientFavorites PRIMARY KEY AUTOINCREMENT,
            PatientPhone TEXT NOT NULL,
            ClinicId INTEGER NOT NULL,
            CreatedAt TEXT NOT NULL,
            CONSTRAINT FK_PatientFavorites_Clinics_ClinicId FOREIGN KEY (ClinicId) REFERENCES Clinics (Id) ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_PatientFavorites_PatientPhone_ClinicId ON PatientFavorites (PatientPhone, ClinicId);
        CREATE TABLE IF NOT EXISTS PatientNotifications (
            Id INTEGER NOT NULL CONSTRAINT PK_PatientNotifications PRIMARY KEY AUTOINCREMENT,
            PatientPhone TEXT NOT NULL,
            AppointmentId INTEGER NULL,
            Type TEXT NOT NULL,
            TitleAr TEXT NOT NULL,
            TitleEn TEXT NOT NULL,
            BodyAr TEXT NOT NULL,
            BodyEn TEXT NOT NULL,
            BookingReference TEXT NULL,
            IsRead INTEGER NOT NULL DEFAULT 0,
            CreatedAt TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_PatientNotifications_PatientPhone_IsRead_CreatedAt ON PatientNotifications (PatientPhone, IsRead, CreatedAt);
    ");
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();
app.UseCors("AllowAll");
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
