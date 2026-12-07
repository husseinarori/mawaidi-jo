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

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 16)
{
    throw new InvalidOperationException(
        "Jwt:Key is missing or too short (minimum 16 characters). Configure it via User Secrets (`dotnet user-secrets set \"Jwt:Key\" \"...\"`), environment variable `Jwt__Key`, or appsettings.<Environment>.json.");
}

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

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not configured. Configure a valid SQL Server connection string targeting MawaidiDB via User Secrets, environment variable `ConnectionStrings__DefaultConnection`, or environment-specific appsettings.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString, sql =>
    {
        sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
        sql.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null);
        sql.CommandTimeout(30);
    }));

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

var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrateOnStartup", app.Environment.IsDevelopment());
var seedOnStartup = app.Configuration.GetValue<bool>("Database:SeedOnStartup", app.Environment.IsDevelopment());

if (autoMigrate || seedOnStartup)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    if (autoMigrate)
    {
        await db.Database.MigrateAsync();
    }

    if (seedOnStartup)
    {
        await AppDbContext.SeedAsync(db);

        // Ensure every active clinic has a ClinicOwner account for portal RBAC compatibility
        var clinicsList = await db.Clinics.AsNoTracking().ToListAsync();
        var existingOwnerClinics = (await db.ClinicUsers
            .AsNoTracking()
            .Where(u => u.Role == "ClinicOwner")
            .Select(u => u.ClinicId)
            .ToListAsync())
            .ToHashSet();

        var existingUsernames = (await db.ClinicUsers
            .AsNoTracking()
            .Select(u => u.UsernameOrEmail.ToUpper())
            .ToListAsync())
            .ToHashSet();

        var addedOwner = false;
        foreach (var clinic in clinicsList)
        {
            if (!existingOwnerClinics.Contains(clinic.Id))
            {
                var uname = clinic.ClinicCode.Trim().ToUpperInvariant();
                if (!existingUsernames.Contains(uname))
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
                    existingUsernames.Add(uname);
                    addedOwner = true;
                }
            }
        }
        if (addedOwner)
            await db.SaveChangesAsync();
    }
}

app.MapGet("/api/v1/health/db", async (AppDbContext db, CancellationToken ct) =>
{
    var canConnect = await db.Database.CanConnectAsync(ct);
    return canConnect
        ? Results.Ok(new { status = "healthy", provider = db.Database.ProviderName, database = db.Database.GetDbConnection().Database })
        : Results.Problem("Cannot connect to SQL Server database.", statusCode: StatusCodes.Status503ServiceUnavailable);
});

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
