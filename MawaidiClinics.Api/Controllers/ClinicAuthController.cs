using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class ClinicAuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IPasswordSecurityService _passwords;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;

    public ClinicAuthController(
        AppDbContext db,
        IConfiguration config,
        IPasswordSecurityService passwords,
        ITokenAndSessionService tokens,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _config = config;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
        _timeProvider = timeProvider;
    }

    internal static async Task<(ClinicUser? User, Clinic? Clinic, int StatusCode, string? ErrorMessage)> AuthenticateClinicUserAsync(
        AppDbContext db,
        IPasswordSecurityService passwords,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider,
        string? identifier,
        string password,
        string? ipAddress,
        CancellationToken ct)
    {
        var key = (identifier ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(password))
        {
            return (null, null, StatusCodes.Status400BadRequest, "يرجى إدخال اسم المستخدم أو رمز العيادة وكلمة المرور");
        }

        var utcNow = timeProvider.UtcNow;
        var lower = key.ToLowerInvariant();
        var user = await db.ClinicUsers
            .IgnoreQueryFilters()
            .Include(u => u.Clinic)
            .FirstOrDefaultAsync(u => u.UsernameOrEmail.ToLower() == lower, ct);

        if (user == null)
        {
            // One-time safe migration compatibility if clinic existed before ClinicUser provisioning
            var upper = key.ToUpperInvariant();
            var clinicFallback = await db.Clinics
                .FirstOrDefaultAsync(c => c.ClinicCode.ToUpper() == upper && c.IsActive, ct);

            if (clinicFallback == null || !passwords.VerifyAndNeedsRehash(password, clinicFallback.PasswordHash, out var upgradedClinicHash))
            {
                await audit.LogAsync(
                    SecurityActorTypes.Anonymous, key, clinicFallback?.Id,
                    "ClinicLoginFailed", "ClinicUser", key, "Failed",
                    new { reason = "InvalidCredentials", ipAddress }, ct);
                return (null, null, StatusCodes.Status401Unauthorized, "اسم المستخدم أو كلمة المرور غير صحيحة");
            }

            if (upgradedClinicHash != null)
                clinicFallback.PasswordHash = upgradedClinicHash;

            user = new ClinicUser
            {
                ClinicId = clinicFallback.Id,
                Clinic = clinicFallback,
                FullName = clinicFallback.NameAr,
                UsernameOrEmail = clinicFallback.ClinicCode,
                PasswordHash = clinicFallback.PasswordHash,
                Role = "ClinicOwner",
                IsActive = true,
                LastLoginAtUtc = utcNow,
                CreatedAt = utcNow
            };
            db.ClinicUsers.Add(user);
            await db.SaveChangesAsync(ct);
            return (user, clinicFallback, StatusCodes.Status200OK, null);
        }

        if (!user.IsActive)
        {
            await audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                "ClinicLoginFailed", "ClinicUser", user.Id.ToString(), "Denied",
                new { reason = "AccountDisabled", ipAddress }, ct);
            return (null, null, StatusCodes.Status403Forbidden, "تم إيقاف هذا الحساب، يرجى مراجعة مدير العيادة");
        }

        if (user.Clinic == null || !user.Clinic.IsActive)
        {
            await audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                "ClinicLoginFailed", "ClinicUser", user.Id.ToString(), "Denied",
                new { reason = "ClinicDisabled", ipAddress }, ct);
            return (null, null, StatusCodes.Status403Forbidden, "العيادة غير مفعلة حالياً");
        }

        if (passwords.IsLockedOut(user.LockoutEndUtc, utcNow))
        {
            await audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                "ClinicLoginLockedOut", "ClinicUser", user.Id.ToString(), "LockedOut",
                new { lockoutEndUtc = user.LockoutEndUtc, ipAddress }, ct);
            return (null, null, StatusCodes.Status423Locked, "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الفاشلة. يرجى المحاولة لاحقاً");
        }

        if (!passwords.VerifyAndNeedsRehash(password, user.PasswordHash, out var upgradedHash))
        {
            var failed = user.FailedLoginCount;
            var lockoutEnd = user.LockoutEndUtc;
            var lockedNow = passwords.RecordFailedAttempt(ref failed, ref lockoutEnd, utcNow);
            user.FailedLoginCount = failed;
            user.LockoutEndUtc = lockoutEnd;
            await db.SaveChangesAsync(ct);

            await audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                lockedNow ? "AccountLockedOut" : "ClinicLoginFailed",
                "ClinicUser", user.Id.ToString(),
                lockedNow ? "LockedOut" : "Failed",
                new { failedCount = failed, ipAddress }, ct);

            return lockedNow
                ? (null, null, StatusCodes.Status423Locked, "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الفاشلة")
                : (null, null, StatusCodes.Status401Unauthorized, "اسم المستخدم أو كلمة المرور غير صحيحة");
        }

        var f = user.FailedLoginCount;
        var l = user.LockoutEndUtc;
        passwords.ResetLockout(ref f, ref l);
        user.FailedLoginCount = f;
        user.LockoutEndUtc = l;
        user.LastLoginAtUtc = utcNow;
        if (upgradedHash != null)
            user.PasswordHash = upgradedHash;

        await db.SaveChangesAsync(ct);
        return (user, user.Clinic, StatusCodes.Status200OK, null);
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthLogin)]
    [HttpPost("clinic-login")]
    public async Task<IActionResult> ClinicLogin([FromBody] PortalLoginRequest req, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var deviceInfo = Request.Headers.UserAgent.ToString();
        var identifier = !string.IsNullOrWhiteSpace(req.UsernameOrEmail) ? req.UsernameOrEmail : req.ClinicCode;

        var (user, clinic, statusCode, error) = await AuthenticateClinicUserAsync(
            _db, _passwords, _audit, _timeProvider, identifier, req.Password, ip, ct);

        if (user == null || clinic == null)
            return StatusCode(statusCode, new { message = error ?? "بيانات الدخول غير صحيحة" });

        var issued = await _tokens.CreateClinicSessionAsync(user, clinic, deviceInfo, ip, ct);
        await _audit.LogAsync(
            SecurityActorTypes.ClinicUser,
            user.Id.ToString(),
            clinic.Id,
            "ClinicLoginSuccess",
            "AuthSession",
            issued.SessionId.ToString(),
            "Success",
            new { role = user.Role, ipAddress = ip },
            ct);

        return Ok(new
        {
            token = issued.AccessToken,
            refreshToken = issued.RefreshToken,
            sessionId = issued.SessionId,
            expiresAtUtc = issued.AccessExpiresAtUtc,
            refreshExpiresAtUtc = issued.RefreshExpiresAtUtc,
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            nameAr = clinic.NameAr,
            autoApproveBookings = clinic.AutoApproveBookings,
            clinicUserId = user.Id,
            fullName = user.FullName,
            usernameOrEmail = user.UsernameOrEmail,
            role = user.Role
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthLogin)]
    [HttpPost("admin-login")]
    public async Task<IActionResult> AdminLogin([FromBody] SuperAdminLoginRequest req, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var deviceInfo = Request.Headers.UserAgent.ToString();
        var username = req.Username.Trim();
        var lower = username.ToLowerInvariant();
        var utcNow = _timeProvider.UtcNow;

        await EnsureSuperAdminBootstrappedIfEmptyAsync(ct);

        var admin = await _db.SuperAdminAccounts
            .FirstOrDefaultAsync(a => a.Username.ToLower() == lower, ct);

        if (admin == null)
        {
            await _audit.LogAsync(
                SecurityActorTypes.Anonymous, username, null,
                "SuperAdminLoginFailed", "SuperAdminAccount", username, "Failed",
                new { reason = "NotFound", ipAddress = ip }, ct);
            return Unauthorized(new { message = "اسم المستخدم أو كلمة مرور المدير العام غير صحيحة" });
        }

        if (!admin.IsActive)
        {
            await _audit.LogAsync(
                SecurityActorTypes.SuperAdmin, admin.Id.ToString(), null,
                "SuperAdminLoginFailed", "SuperAdminAccount", admin.Id.ToString(), "Denied",
                new { reason = "AccountDisabled", ipAddress = ip }, ct);
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "حساب المدير العام معطل حالياً" });
        }

        if (_passwords.IsLockedOut(admin.LockoutEndUtc, utcNow))
        {
            await _audit.LogAsync(
                SecurityActorTypes.SuperAdmin, admin.Id.ToString(), null,
                "SuperAdminLoginLockedOut", "SuperAdminAccount", admin.Id.ToString(), "LockedOut",
                new { lockoutEndUtc = admin.LockoutEndUtc, ipAddress = ip }, ct);
            return StatusCode(StatusCodes.Status423Locked, new { message = "تم قفل حساب المدير العام مؤقتاً بسبب محاولات فاشلة متكررة" });
        }

        if (!_passwords.VerifyAndNeedsRehash(req.Password, admin.PasswordHash, out var upgradedHash))
        {
            var failed = admin.FailedLoginCount;
            var lockoutEnd = admin.LockoutEndUtc;
            var lockedNow = _passwords.RecordFailedAttempt(ref failed, ref lockoutEnd, utcNow);
            admin.FailedLoginCount = failed;
            admin.LockoutEndUtc = lockoutEnd;
            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync(
                SecurityActorTypes.SuperAdmin, admin.Id.ToString(), null,
                lockedNow ? "AccountLockedOut" : "SuperAdminLoginFailed",
                "SuperAdminAccount", admin.Id.ToString(),
                lockedNow ? "LockedOut" : "Failed",
                new { failedCount = failed, ipAddress = ip }, ct);

            return lockedNow
                ? StatusCode(StatusCodes.Status423Locked, new { message = "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الفاشلة" })
                : Unauthorized(new { message = "اسم المستخدم أو كلمة مرور المدير العام غير صحيحة" });
        }

        var f = admin.FailedLoginCount;
        var l = admin.LockoutEndUtc;
        _passwords.ResetLockout(ref f, ref l);
        admin.FailedLoginCount = f;
        admin.LockoutEndUtc = l;
        admin.LastLoginAtUtc = utcNow;
        if (upgradedHash != null)
            admin.PasswordHash = upgradedHash;
        await _db.SaveChangesAsync(ct);

        var issued = await _tokens.CreateSuperAdminSessionAsync(admin, deviceInfo, ip, ct);
        await _audit.LogAsync(
            SecurityActorTypes.SuperAdmin,
            admin.Id.ToString(),
            null,
            "SuperAdminLoginSuccess",
            "AuthSession",
            issued.SessionId.ToString(),
            "Success",
            new { ipAddress = ip },
            ct);

        return Ok(new SuperAdminLoginResponse(
            Token: issued.AccessToken,
            Username: admin.Username,
            Role: "SuperAdmin",
            RefreshToken: issued.RefreshToken,
            ExpiresAtUtc: issued.AccessExpiresAtUtc,
            SessionId: issued.SessionId,
            MustChangePassword: admin.MustChangePassword,
            MfaEnabled: admin.MfaEnabled
        ));
    }

    /// <summary>
    /// Safely bootstraps the very first SuperAdmin account ONLY when SuperAdminAccounts is empty
    /// and external secrets are provided via User Secrets / Environment Variables.
    /// </summary>
    internal async Task EnsureSuperAdminBootstrappedIfEmptyAsync(CancellationToken ct)
    {
        if (await _db.SuperAdminAccounts.AnyAsync(ct))
            return;

        var bootUser = _config["SuperAdminBootstrap:Username"] ?? _config["SuperAdmin:Username"];
        var bootPass = _config["SuperAdminBootstrap:Password"] ?? _config["SuperAdmin:Password"];
        if (string.IsNullOrWhiteSpace(bootUser) || string.IsNullOrWhiteSpace(bootPass))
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
