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
    private readonly IPasswordSecurityService _passwords;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IClinicAuthService _clinicAuth;
    private readonly ISuperAdminBootstrapService _superAdminBootstrap;

    public ClinicAuthController(
        AppDbContext db,
        IPasswordSecurityService passwords,
        ITokenAndSessionService tokens,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider,
        IClinicAuthService clinicAuth,
        ISuperAdminBootstrapService superAdminBootstrap)
    {
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
        _timeProvider = timeProvider;
        _clinicAuth = clinicAuth;
        _superAdminBootstrap = superAdminBootstrap;
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthLogin)]
    [HttpPost("clinic-login")]
    public async Task<IActionResult> ClinicLogin([FromBody] PortalLoginRequest req, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var deviceInfo = Request.Headers.UserAgent.ToString();
        var identifier = !string.IsNullOrWhiteSpace(req.UsernameOrEmail) ? req.UsernameOrEmail : req.ClinicCode;

        var result = await _clinicAuth.AuthenticateAsync(identifier, req.Password, ip, ct);
        if (result.User == null || result.Clinic == null)
            return StatusCode(result.StatusCode, new { message = result.ErrorMessage ?? "بيانات الدخول غير صحيحة" });

        var user = result.User;
        var clinic = result.Clinic;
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

        await _superAdminBootstrap.EnsureBootstrappedIfEmptyAsync(ct);

        var admin = await _db.SuperAdminAccounts
            .FirstOrDefaultAsync(a => a.Username.ToLower() == lower, ct);

        if (admin == null)
        {
            var maskedAdmin = TokenAndSessionService.ComputeSha256Hex(username)[..12];
            await _audit.LogAsync(
                SecurityActorTypes.Anonymous, $"anon_{maskedAdmin}", null,
                "SuperAdminLoginFailed", "SuperAdminAccount", $"hash_{maskedAdmin}", "Failed",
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
}
