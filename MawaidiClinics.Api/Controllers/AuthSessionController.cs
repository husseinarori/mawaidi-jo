using System.Security.Claims;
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
public class AuthSessionController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITokenAndSessionService _tokens;
    private readonly IPasswordSecurityService _passwords;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;

    public AuthSessionController(
        AppDbContext db,
        ITokenAndSessionService tokens,
        IPasswordSecurityService passwords,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _tokens = tokens;
        _passwords = passwords;
        _audit = audit;
        _timeProvider = timeProvider;
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthRefresh)]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest req, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var deviceInfo = Request.Headers.UserAgent.ToString();

        var res = await _tokens.RefreshSessionAsync(req.RefreshToken, deviceInfo, ip, ct);
        if (!res.Success || res.Tokens == null)
        {
            return StatusCode(res.HttpStatusCode, new
            {
                error = res.ErrorCode,
                message = res.ErrorMessageAr
            });
        }

        return Ok(new
        {
            token = res.Tokens.AccessToken,
            refreshToken = res.Tokens.RefreshToken,
            sessionId = res.Tokens.SessionId,
            expiresAtUtc = res.Tokens.AccessExpiresAtUtc,
            refreshExpiresAtUtc = res.Tokens.RefreshExpiresAtUtc,
            actorType = res.Session?.ActorType,
            role = res.Session?.Role,
            clinicId = res.Session?.ClinicId
        });
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest? req, CancellationToken ct)
    {
        var actorType = User.GetActorType();
        var actorId = User.GetActorNumericId();
        var sessionId = User.GetSessionId();

        if (string.IsNullOrWhiteSpace(actorType) || !actorId.HasValue)
            return Unauthorized();

        if (sessionId.HasValue)
        {
            await _tokens.RevokeSessionByIdAsync(sessionId.Value, actorType, actorId.Value, "UserLogout", ct: ct);
        }
        else if (!string.IsNullOrWhiteSpace(req?.RefreshToken))
        {
            var hash = TokenAndSessionService.ComputeSha256Hex(req.RefreshToken.Trim());
            var sid = await _db.AuthRefreshTokens
                .Where(t => t.TokenHash == hash)
                .Select(t => (Guid?)t.SessionId)
                .FirstOrDefaultAsync(ct);
            if (sid.HasValue)
                await _tokens.RevokeSessionByIdAsync(sid.Value, actorType, actorId.Value, "UserLogoutByToken", ct: ct);
        }

        return Ok(new { message = "تم تسجيل الخروج وإبطال الجلسة بنجاح" });
    }

    [Authorize]
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        var actorType = User.GetActorType();
        var actorId = User.GetActorNumericId();
        if (string.IsNullOrWhiteSpace(actorType) || !actorId.HasValue)
            return Unauthorized();

        var count = await _tokens.RevokeAllSessionsForActorAsync(actorType, actorId.Value, "UserLogoutAll", ct: ct);
        return Ok(new { message = "تم تسجيل الخروج من جميع الأجهزة", revokedCount = count });
    }

    [Authorize]
    [HttpGet("sessions")]
    public async Task<IActionResult> GetMySessions(CancellationToken ct)
    {
        var actorType = User.GetActorType();
        var actorId = User.GetActorNumericId();
        if (string.IsNullOrWhiteSpace(actorType) || !actorId.HasValue)
            return Unauthorized();

        var list = await _tokens.GetActorSessionsAsync(actorType, actorId.Value, User.GetSessionId(), ct);
        return Ok(list);
    }

    [Authorize]
    [HttpDelete("sessions/{sessionId:guid}")]
    public async Task<IActionResult> RevokeMySession(Guid sessionId, CancellationToken ct)
    {
        var actorType = User.GetActorType();
        var actorId = User.GetActorNumericId();
        if (string.IsNullOrWhiteSpace(actorType) || !actorId.HasValue)
            return Unauthorized();

        var exists = await _db.AuthSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (exists == null)
            return NotFound(new { message = "الجلسة غير موجودة" });

        if (!string.Equals(exists.ActorType, actorType, StringComparison.Ordinal) || exists.ActorId != actorId.Value)
        {
            await _audit.LogHttpActorAsync("UnauthorizedSessionRevoke", "AuthSession", sessionId.ToString(), "Denied", ct: ct);
            return Forbid();
        }

        await _tokens.RevokeSessionByIdAsync(sessionId, actorType, actorId.Value, "UserRevokedSession", ct: ct);
        return Ok(new { message = "تم إبطال الجلسة المحددة بنجاح", sessionId });
    }

    [Authorize]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthLogin)]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req, CancellationToken ct)
    {
        var actorType = User.GetActorType();
        var actorId = User.GetActorNumericId();
        if (string.IsNullOrWhiteSpace(actorType) || !actorId.HasValue)
            return Unauthorized();

        var strength = _passwords.ValidatePasswordStrength(req.NewPassword);
        if (!strength.IsValid)
            return BadRequest(new { message = strength.ErrorMessageAr });

        var utcNow = _timeProvider.UtcNow;

        switch (actorType)
        {
            case SecurityActorTypes.ClinicUser:
            {
                var user = await _db.ClinicUsers.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == actorId.Value, ct);
                if (user == null || !user.IsActive) return Unauthorized();
                if (!_passwords.VerifyAndNeedsRehash(req.CurrentPassword, user.PasswordHash, out _))
                    return Unauthorized(new { message = "كلمة المرور الحالية غير صحيحة" });

                user.PasswordHash = _passwords.HashPassword(req.NewPassword);
                user.PasswordChangedAtUtc = utcNow;
                await _db.SaveChangesAsync(ct);
                break;
            }
            case SecurityActorTypes.Patient:
            {
                var patient = await _db.PatientAccounts.FirstOrDefaultAsync(p => p.Id == actorId.Value, ct);
                if (patient == null || !patient.IsActive) return Unauthorized();
                if (!_passwords.VerifyAndNeedsRehash(req.CurrentPassword, patient.PasswordHash, out _))
                    return Unauthorized(new { message = "كلمة المرور الحالية غير صحيحة" });

                patient.PasswordHash = _passwords.HashPassword(req.NewPassword);
                patient.PasswordChangedAtUtc = utcNow;
                await _db.SaveChangesAsync(ct);
                break;
            }
            case SecurityActorTypes.SuperAdmin:
            {
                var admin = await _db.SuperAdminAccounts.FirstOrDefaultAsync(a => a.Id == actorId.Value, ct);
                if (admin == null || !admin.IsActive) return Unauthorized();
                if (!_passwords.VerifyAndNeedsRehash(req.CurrentPassword, admin.PasswordHash, out _))
                    return Unauthorized(new { message = "كلمة المرور الحالية غير صحيحة" });

                admin.PasswordHash = _passwords.HashPassword(req.NewPassword);
                admin.MustChangePassword = false;
                admin.PasswordChangedAtUtc = utcNow;
                await _db.SaveChangesAsync(ct);
                break;
            }
            default:
                return Unauthorized();
        }

        await _tokens.RevokeAllSessionsForActorAsync(actorType, actorId.Value, "PasswordChanged", exceptSessionId: null, ct: ct);
        await _audit.LogHttpActorAsync("PasswordChanged", actorType, actorId.Value.ToString(), "Success", ct: ct);

        return Ok(new { message = "تم تغيير كلمة المرور وإبطال الجلسات السابقة بنجاح" });
    }
}
