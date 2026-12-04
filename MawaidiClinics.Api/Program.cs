using System.Text;
using System.Threading.RateLimiting;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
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
    await db.Database.EnsureCreatedAsync();

    // Safely migrate additive Doctor columns for existing SQLite databases before EF queries run
    var conn = db.Database.GetDbConnection();
    await conn.OpenAsync();
    try
    {
        var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "PRAGMA table_info(Doctors);";
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                existingCols.Add(reader.GetString(1));
            }
        }
        if (!existingCols.Contains("BioAr"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Doctors ADD COLUMN BioAr TEXT NULL;");
        if (!existingCols.Contains("ExperienceYears"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Doctors ADD COLUMN ExperienceYears INTEGER NULL;");
        if (!existingCols.Contains("PhotoUrl"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Doctors ADD COLUMN PhotoUrl TEXT NULL;");
    }
    finally
    {
        await conn.CloseAsync();
    }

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
        CREATE TABLE IF NOT EXISTS ClinicUsers (
            Id INTEGER NOT NULL CONSTRAINT PK_ClinicUsers PRIMARY KEY AUTOINCREMENT,
            ClinicId INTEGER NOT NULL,
            FullName TEXT NOT NULL,
            UsernameOrEmail TEXT NOT NULL,
            PasswordHash TEXT NOT NULL,
            Role TEXT NOT NULL DEFAULT 'Receptionist',
            IsActive INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL,
            CONSTRAINT FK_ClinicUsers_Clinics_ClinicId FOREIGN KEY (ClinicId) REFERENCES Clinics (Id) ON DELETE CASCADE
        );
        CREATE UNIQUE INDEX IF NOT EXISTS IX_ClinicUsers_UsernameOrEmail ON ClinicUsers (UsernameOrEmail);
        CREATE INDEX IF NOT EXISTS IX_ClinicUsers_ClinicId_IsActive ON ClinicUsers (ClinicId, IsActive);
        CREATE TABLE IF NOT EXISTS ClinicReviews (
            Id INTEGER NOT NULL CONSTRAINT PK_ClinicReviews PRIMARY KEY AUTOINCREMENT,
            ClinicId INTEGER NOT NULL,
            DoctorId INTEGER NULL,
            PatientAccountId INTEGER NULL,
            ReviewerName TEXT NOT NULL,
            PatientPhone TEXT NOT NULL,
            Rating INTEGER NOT NULL,
            Comment TEXT NULL,
            CreatedAt TEXT NOT NULL,
            UpdatedAt TEXT NULL,
            CONSTRAINT FK_ClinicReviews_Clinics_ClinicId FOREIGN KEY (ClinicId) REFERENCES Clinics (Id) ON DELETE CASCADE,
            CONSTRAINT FK_ClinicReviews_Doctors_DoctorId FOREIGN KEY (DoctorId) REFERENCES Doctors (Id) ON DELETE SET NULL
        );
        CREATE INDEX IF NOT EXISTS IX_ClinicReviews_ClinicId_CreatedAt ON ClinicReviews (ClinicId, CreatedAt);
        CREATE INDEX IF NOT EXISTS IX_ClinicReviews_DoctorId_CreatedAt ON ClinicReviews (DoctorId, CreatedAt);
        CREATE TABLE IF NOT EXISTS ClinicTreatments (
            Id INTEGER NOT NULL CONSTRAINT PK_ClinicTreatments PRIMARY KEY AUTOINCREMENT,
            ClinicId INTEGER NOT NULL,
            NameAr TEXT NOT NULL,
            NameEn TEXT NULL,
            CategoryAr TEXT NULL,
            CategoryEn TEXT NULL,
            DescriptionAr TEXT NULL,
            DescriptionEn TEXT NULL,
            PriceJod TEXT NULL,
            DurationMinutes INTEGER NULL,
            IsAvailable INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL,
            CONSTRAINT FK_ClinicTreatments_Clinics_ClinicId FOREIGN KEY (ClinicId) REFERENCES Clinics (Id) ON DELETE CASCADE
        );
        CREATE INDEX IF NOT EXISTS IX_ClinicTreatments_ClinicId_IsAvailable ON ClinicTreatments (ClinicId, IsAvailable);
    ");

    await AppDbContext.SeedAsync(db);

    // Auto-migrate primary clinic login as ClinicOwner if missing
    var clinicsList = await db.Clinics.AsNoTracking().ToListAsync();
    var existingOwnerClinics = (await db.ClinicUsers
        .AsNoTracking()
        .Where(u => u.Role == "ClinicOwner")
        .Select(u => u.ClinicId)
        .ToListAsync())
        .ToHashSet();

    var addedOwner = false;
    foreach (var clinic in clinicsList)
    {
        if (!existingOwnerClinics.Contains(clinic.Id))
        {
            var uname = clinic.ClinicCode.Trim().ToUpperInvariant();
            if (!await db.ClinicUsers.AnyAsync(u => u.UsernameOrEmail.ToUpper() == uname))
            {
                db.ClinicUsers.Add(new ClinicUser
                {
                    ClinicId = clinic.Id,
                    FullName = clinic.NameAr,
                    UsernameOrEmail = uname,
                    PasswordHash = clinic.PasswordHash,
                    Role = "ClinicOwner",
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
                addedOwner = true;
            }
        }
    }
    if (addedOwner)
        await db.SaveChangesAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();
app.UseCors("AllowAll");
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var ext = Path.GetExtension(ctx.File.Name);
        if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".js", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".css", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            ctx.Context.Response.Headers["Pragma"] = "no-cache";
            ctx.Context.Response.Headers["Expires"] = "0";
        }
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
