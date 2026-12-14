using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Configuration;

public static class ServiceRegistrationExtensions
{
    public static IServiceCollection AddMawaidiPersistenceAndServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not configured. Configure a valid SQL Server connection string targeting MawaidiDB via User Secrets, environment variable `ConnectionStrings__DefaultConnection`, or environment-specific appsettings.");
        }

        services.AddHttpContextAccessor();
        services.AddScoped<ITenantContext, HttpTenantContext>();

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                sql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorNumbersToAdd: null);
                sql.CommandTimeout(30);
            }));

        services.Configure<OutboxOptions>(configuration.GetSection("Outbox"));
        services.Configure<ReminderOptions>(configuration.GetSection("Reminders"));
        services.Configure<NotificationProvidersOptions>(configuration.GetSection("Notifications"));

        services.AddHttpClient("ClinicWebhookClient")
            .ConfigurePrimaryHttpMessageHandler(() =>
                UrlSecurityValidator.CreateSsrfSafeHandler(allowHttpLocalhost: environment.IsDevelopment()));
        services.AddHttpClient("NotificationChannelClient", c => c.Timeout = TimeSpan.FromSeconds(12));

        // Core security, time, media, and authentication services
        services.AddSingleton<IJordanTimeProvider, JordanTimeService>();
        services.AddSingleton<IPasswordSecurityService, PasswordSecurityService>();
        services.AddSingleton<IWebhookQueue, NoOpWebhookQueue>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<ITokenAndSessionService, TokenAndSessionService>();
        services.AddScoped<IClinicAuthService, ClinicAuthService>();
        services.AddScoped<ISuperAdminBootstrapService, SuperAdminBootstrapService>();
        services.AddScoped<IMediaStorageService, MediaStorageService>();
        services.AddScoped<IReviewService, ReviewService>();

        // Booking engine, lifecycle, and outbox/notifications
        services.AddScoped<ISlotEngineService, SlotEngineService>();
        services.AddScoped<IBookingLifecycleService, BookingLifecycleService>();
        services.AddScoped<IWebhookDispatcherService, WebhookDispatcherService>();
        services.AddScoped<IFcmNotificationProvider, FcmNotificationProvider>();
        services.AddScoped<ISmsNotificationProvider, SmsNotificationProvider>();
        services.AddScoped<IWhatsappNotificationProvider, WhatsappNotificationProvider>();
        services.AddScoped<IEmailNotificationProvider, EmailNotificationProvider>();
        services.AddScoped<INotificationChannelRouter, NotificationChannelRouter>();
        services.AddScoped<IOutboxService, OutboxService>();
        services.AddScoped<IPatientNotificationService, PatientNotificationService>();
        services.AddScoped<IBookingTransactionService, BookingTransactionService>();

        // Background workers
        services.AddHostedService<OutboxProcessorWorker>();
        services.AddHostedService<AppointmentReminderWorker>();

        return services;
    }

    public static async Task InitializeMawaidiDatabaseAsync(this WebApplication app)
    {
        var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrateOnStartup", app.Environment.IsDevelopment());
        var seedOnStartup = app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:SeedOnStartup", true);

        if (!autoMigrate && !seedOnStartup)
            return;

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (autoMigrate)
        {
            await db.Database.MigrateAsync();
        }

        if (seedOnStartup)
        {
            await AppDbContext.SeedAsync(db);
            await EnsureClinicOwnerUsersSyncedAsync(db);

            var bootstrapper = scope.ServiceProvider.GetRequiredService<ISuperAdminBootstrapService>();
            await bootstrapper.EnsureBootstrappedIfEmptyAsync(CancellationToken.None);
        }
    }

    private static async Task EnsureClinicOwnerUsersSyncedAsync(AppDbContext db)
    {
        var clinicsList = await db.Clinics.AsNoTracking().ToListAsync();
        var existingOwnerClinics = (await db.ClinicUsers
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(u => u.Role == "ClinicOwner")
            .Select(u => u.ClinicId)
            .ToListAsync())
            .ToHashSet();

        var existingUsernames = (await db.ClinicUsers
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Select(u => u.UsernameOrEmail.ToUpper())
            .ToListAsync())
            .ToHashSet();

        var addedOwner = false;
        foreach (var clinic in clinicsList)
        {
            if (existingOwnerClinics.Contains(clinic.Id))
                continue;

            var uname = clinic.ClinicCode.Trim().ToUpperInvariant();
            if (existingUsernames.Contains(uname))
                continue;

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

        if (addedOwner)
            await db.SaveChangesAsync();
    }
}
