using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Services;

public interface ISuperAdminBootstrapService
{
    Task EnsureBootstrappedIfEmptyAsync(CancellationToken ct = default);
}

public sealed class SuperAdminBootstrapService : ISuperAdminBootstrapService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IPasswordSecurityService _passwords;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;

    public SuperAdminBootstrapService(
        AppDbContext db,
        IConfiguration config,
        IPasswordSecurityService passwords,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _config = config;
        _passwords = passwords;
        _audit = audit;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Safely bootstraps the very first SuperAdmin account ONLY when SuperAdminAccounts is empty
    /// and external secrets are provided via User Secrets / Environment Variables.
    /// </summary>
    public async Task EnsureBootstrappedIfEmptyAsync(CancellationToken ct = default)
    {
        if (await _db.SuperAdminAccounts.AnyAsync(ct))
            return;

        var bootUser = _config["SuperAdminBootstrap:Username"] ?? _config["SuperAdmin:Username"];
        var bootPass = _config["SuperAdminBootstrap:Password"] ?? _config["SuperAdmin:Password"];
        if (string.IsNullOrWhiteSpace(bootUser) || string.IsNullOrWhiteSpace(bootPass))
            return;

        var bootStrength = _passwords.ValidatePasswordStrength(bootPass);
        if (!bootStrength.IsValid)
            return;

        var admin = new SuperAdminAccount
        {
            Username = bootUser.Trim(),
            FullName = "مدير النظام الرئيسي",
            PasswordHash = _passwords.HashPassword(bootPass),
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = _timeProvider.UtcNow
        };

        _db.SuperAdminAccounts.Add(admin);
        try
        {
            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync(
                SecurityActorTypes.System, "Bootstrap", null,
                "SuperAdminBootstrapped", "SuperAdminAccount", admin.Id.ToString(),
                "Success", new { username = admin.Username }, ct);
        }
        catch (DbUpdateException)
        {
            // Ignore race if another instance bootstrapped concurrently
        }
    }
}
