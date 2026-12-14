using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/patient")]
public class PatientAuthAndPortalController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IPasswordSecurityService _passwords;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;

    public PatientAuthAndPortalController(
        AppDbContext db,
        IJordanTimeProvider timeProvider,
        IPasswordSecurityService passwords,
        ITokenAndSessionService tokens,
        IAuditLogService audit)
    {
        _db = db;
        _timeProvider = timeProvider;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
    }

    private static string NormalizeJordanPhone(string raw)
        => PhoneNormalizer.NormalizeJordanPhone(raw);

    private static bool IsValidJordanPhone(string phone)
        => PhoneNormalizer.IsValidJordanPhone(phone);

    private string? GetPatientPhone() => User.FindFirst("patientPhone")?.Value;

    private int? GetPatientId() =>
        int.TryParse(User.FindFirst("patientId")?.Value, out var id) ? id : null;

    private DateOnly GetJordanToday() => _timeProvider.JordanToday;

    private async Task<PatientProfileDto> BuildProfileDtoAsync(PatientAccount acc, CancellationToken ct)
    {
        var today = GetJordanToday();
        var upcomingCount = await _db.Appointments.CountAsync(a =>
            a.PatientPhone == acc.Phone &&
            a.AppointmentDate >= today &&
            a.Status != AppointmentStatus.CancelledByPatient &&
            a.Status != AppointmentStatus.CancelledByClinic &&
            a.Status != AppointmentStatus.RejectedByClinic &&
            a.Status != AppointmentStatus.Completed, ct);

        var favCount = await _db.PatientFavorites.CountAsync(f => f.PatientPhone == acc.Phone, ct);
        var unreadCount = await _db.PatientNotifications.CountAsync(n => n.PatientPhone == acc.Phone && !n.IsRead, ct);

        return new PatientProfileDto(
            Id: acc.Id,
            FullName: acc.FullName,
            Phone: acc.Phone,
            Email: acc.Email,
            PreferredLanguage: acc.PreferredLanguage,
            NotificationsEnabled: acc.NotificationsEnabled,
            UpcomingCount: upcomingCount,
            FavoritesCount: favCount,
            UnreadNotificationsCount: unreadCount
        );
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthRegister)]
    [HttpPost("auth/register")]
    public async Task<ActionResult<PatientAuthResponse>> Register([FromBody] PatientRegisterRequest req, CancellationToken ct)
    {
        var phone = NormalizeJordanPhone(req.Phone);
        if (!IsValidJordanPhone(phone))
            return BadRequest(new { message = "رقم الهاتف الأردني غير صالح (يجب أن يبدأ بـ 077 أو 078 أو 079)" });

        var strength = _passwords.ValidatePasswordStrength(req.Password);
        if (!strength.IsValid)
            return BadRequest(new { message = strength.ErrorMessageAr });

        if (await _db.PatientAccounts.AnyAsync(p => p.Phone == phone, ct))
            return Conflict(new { message = "رقم الهاتف مسجل مسبقاً، يمكنك تسجيل الدخول مباشرة" });

        var lang = string.Equals(req.PreferredLanguage, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
        var utcNow = _timeProvider.UtcNow;
        var acc = new PatientAccount
        {
            FullName = req.FullName.Trim(),
            Phone = phone,
            Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim(),
            PasswordHash = _passwords.HashPassword(req.Password),
            PreferredLanguage = lang,
            NotificationsEnabled = true,
            IsActive = true,
            LastLoginAtUtc = utcNow,
            CreatedAt = utcNow
        };

        _db.PatientAccounts.Add(acc);
        await _db.SaveChangesAsync(ct);

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var issued = await _tokens.CreatePatientSessionAsync(acc, Request.Headers.UserAgent.ToString(), ip, ct);
        await _audit.LogAsync(
            SecurityActorTypes.Patient, acc.Id.ToString(), null,
            "PatientRegistered", "PatientAccount", acc.Id.ToString(), "Success",
            new { ipAddress = ip }, ct);

        var profile = await BuildProfileDtoAsync(acc, ct);
        return Ok(new PatientAuthResponse(issued.AccessToken, profile, issued.RefreshToken, issued.AccessExpiresAtUtc, issued.SessionId));
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthLogin)]
    [HttpPost("auth/login")]
    public async Task<ActionResult<PatientAuthResponse>> Login([FromBody] PatientLoginRequest req, CancellationToken ct)
    {
        var phone = NormalizeJordanPhone(req.Phone);
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var utcNow = _timeProvider.UtcNow;
        var acc = await _db.PatientAccounts.FirstOrDefaultAsync(p => p.Phone == phone, ct);

        if (acc == null)
        {
            var maskedPhone = TokenAndSessionService.ComputeSha256Hex(phone)[..12];
            await _audit.LogAsync(
                SecurityActorTypes.Anonymous, $"anon_{maskedPhone}", null,
                "PatientLoginFailed", "PatientAccount", $"hash_{maskedPhone}", "Failed",
                new { reason = "NotFound", ipAddress = ip }, ct);
            return Unauthorized(new { message = "رقم الهاتف أو كلمة المرور غير صحيحة" });
        }

        if (!acc.IsActive)
        {
            await _audit.LogAsync(
                SecurityActorTypes.Patient, acc.Id.ToString(), null,
                "PatientLoginFailed", "PatientAccount", acc.Id.ToString(), "Denied",
                new { reason = "AccountDisabled", ipAddress = ip }, ct);
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "تم تعطيل هذا الحساب" });
        }

        if (_passwords.IsLockedOut(acc.LockoutEndUtc, utcNow))
        {
            await _audit.LogAsync(
                SecurityActorTypes.Patient, acc.Id.ToString(), null,
                "PatientLoginLockedOut", "PatientAccount", acc.Id.ToString(), "LockedOut",
                new { lockoutEndUtc = acc.LockoutEndUtc, ipAddress = ip }, ct);
            return StatusCode(StatusCodes.Status423Locked, new { message = "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الفاشلة" });
        }

        if (!_passwords.VerifyAndNeedsRehash(req.Password, acc.PasswordHash, out var upgradedHash))
        {
            var failed = acc.FailedLoginCount;
            var lockoutEnd = acc.LockoutEndUtc;
            var lockedNow = _passwords.RecordFailedAttempt(ref failed, ref lockoutEnd, utcNow);
            acc.FailedLoginCount = failed;
            acc.LockoutEndUtc = lockoutEnd;
            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync(
                SecurityActorTypes.Patient, acc.Id.ToString(), null,
                lockedNow ? "AccountLockedOut" : "PatientLoginFailed",
                "PatientAccount", acc.Id.ToString(),
                lockedNow ? "LockedOut" : "Failed",
                new { failedCount = failed, ipAddress = ip }, ct);

            return lockedNow
                ? StatusCode(StatusCodes.Status423Locked, new { message = "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الفاشلة" })
                : Unauthorized(new { message = "رقم الهاتف أو كلمة المرور غير صحيحة" });
        }

        var f = acc.FailedLoginCount;
        var l = acc.LockoutEndUtc;
        _passwords.ResetLockout(ref f, ref l);
        acc.FailedLoginCount = f;
        acc.LockoutEndUtc = l;
        acc.LastLoginAtUtc = utcNow;
        if (upgradedHash != null)
            acc.PasswordHash = upgradedHash;
        await _db.SaveChangesAsync(ct);

        var issued = await _tokens.CreatePatientSessionAsync(acc, Request.Headers.UserAgent.ToString(), ip, ct);
        await _audit.LogAsync(
            SecurityActorTypes.Patient, acc.Id.ToString(), null,
            "PatientLoginSuccess", "AuthSession", issued.SessionId.ToString(), "Success",
            new { ipAddress = ip }, ct);

        var profile = await BuildProfileDtoAsync(acc, ct);
        return Ok(new PatientAuthResponse(issued.AccessToken, profile, issued.RefreshToken, issued.AccessExpiresAtUtc, issued.SessionId));
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthRefresh)]
    [HttpPost("auth/refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest req, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var res = await _tokens.RefreshSessionAsync(req.RefreshToken, Request.Headers.UserAgent.ToString(), ip, ct);
        if (!res.Success || res.Tokens == null)
            return StatusCode(res.HttpStatusCode, new { error = res.ErrorCode, message = res.ErrorMessageAr });

        return Ok(new
        {
            token = res.Tokens.AccessToken,
            refreshToken = res.Tokens.RefreshToken,
            sessionId = res.Tokens.SessionId,
            expiresAtUtc = res.Tokens.AccessExpiresAtUtc,
            refreshExpiresAtUtc = res.Tokens.RefreshExpiresAtUtc
        });
    }

    [HttpGet("profile")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<ActionResult<PatientProfileDto>> GetProfile(CancellationToken ct)
    {
        var id = GetPatientId();
        if (id == null) return Unauthorized();

        var acc = await _db.PatientAccounts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id.Value, ct);
        if (acc == null) return NotFound();

        return Ok(await BuildProfileDtoAsync(acc, ct));
    }

    [HttpPut("profile")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<ActionResult<PatientProfileDto>> UpdateProfile([FromBody] PatientUpdateProfileRequest req, CancellationToken ct)
    {
        var id = GetPatientId();
        if (id == null) return Unauthorized();

        var acc = await _db.PatientAccounts.FirstOrDefaultAsync(p => p.Id == id.Value, ct);
        if (acc == null) return NotFound();

        acc.FullName = req.FullName.Trim();
        acc.Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim();
        if (!string.IsNullOrWhiteSpace(req.PreferredLanguage))
            acc.PreferredLanguage = req.PreferredLanguage.Trim().ToLowerInvariant() == "en" ? "en" : "ar";
        if (req.NotificationsEnabled.HasValue)
            acc.NotificationsEnabled = req.NotificationsEnabled.Value;
        acc.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Ok(await BuildProfileDtoAsync(acc, ct));
    }

    [HttpGet("favorites")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<ActionResult<List<ClinicSummaryDto>>> GetFavorites(CancellationToken ct)
    {
        var phone = GetPatientPhone();
        if (string.IsNullOrWhiteSpace(phone)) return Unauthorized();

        var favClinicIds = await _db.PatientFavorites
            .AsNoTracking()
            .Where(f => f.PatientPhone == phone)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => f.ClinicId)
            .ToListAsync(ct);

        if (favClinicIds.Count == 0)
            return Ok(new List<ClinicSummaryDto>());

        var clinics = await _db.Clinics
            .AsNoTracking()
            .AsSplitQuery()
            .Include(c => c.CityArea)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Schedules)
            .Where(c => c.IsActive && favClinicIds.Contains(c.Id))
            .ToListAsync(ct);

        var dtoList = clinics
            .OrderBy(c => favClinicIds.IndexOf(c.Id))
            .Select(c => DomainMappers.ToClinicSummaryDto(c))
            .ToList();

        return Ok(dtoList);
    }

    [HttpPost("favorites/{clinicId:int}")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<IActionResult> AddFavorite(int clinicId, CancellationToken ct)
    {
        var phone = GetPatientPhone();
        if (string.IsNullOrWhiteSpace(phone)) return Unauthorized();

        var clinicExists = await _db.Clinics.AnyAsync(c => c.Id == clinicId && c.IsActive, ct);
        if (!clinicExists) return NotFound(new { message = "العيادة غير موجودة" });

        var exists = await _db.PatientFavorites.AnyAsync(f => f.PatientPhone == phone && f.ClinicId == clinicId, ct);
        if (!exists)
        {
            _db.PatientFavorites.Add(new PatientFavorite
            {
                PatientPhone = phone,
                ClinicId = clinicId,
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new { message = "تمت إضافة العيادة إلى المفضلة", clinicId });
    }

    [HttpDelete("favorites/{clinicId:int}")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<IActionResult> RemoveFavorite(int clinicId, CancellationToken ct)
    {
        var phone = GetPatientPhone();
        if (string.IsNullOrWhiteSpace(phone)) return Unauthorized();

        var fav = await _db.PatientFavorites.FirstOrDefaultAsync(f => f.PatientPhone == phone && f.ClinicId == clinicId, ct);
        if (fav != null)
        {
            _db.PatientFavorites.Remove(fav);
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new { message = "تمت إزالة العيادة من المفضلة", clinicId });
    }

    [HttpGet("notifications")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<IActionResult> GetNotifications(CancellationToken ct)
    {
        var phone = GetPatientPhone();
        if (string.IsNullOrWhiteSpace(phone)) return Unauthorized();

        // Generate appointment reminders for confirmed upcoming visits within today..tomorrow if missing
        var today = GetJordanToday();
        var tomorrow = today.AddDays(1);
        var upcomingSoon = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
            .Where(a => a.PatientPhone == phone
                     && (a.AppointmentDate == today || a.AppointmentDate == tomorrow)
                     && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.SyncedWithClinic))
            .ToListAsync(ct);

        if (upcomingSoon.Count > 0)
        {
            var upcomingIds = upcomingSoon.Select(a => a.Id).ToList();
            var existingReminders = (await _db.PatientNotifications
                .Where(n => n.PatientPhone == phone && n.Type == "AppointmentReminder" && n.AppointmentId != null && upcomingIds.Contains(n.AppointmentId.Value))
                .Select(n => n.AppointmentId!.Value)
                .ToListAsync(ct))
                .ToHashSet();

            var added = false;
            foreach (var appt in upcomingSoon)
            {
                if (!existingReminders.Contains(appt.Id))
                {
                    _db.PatientNotifications.Add(new PatientNotification
                    {
                        PatientPhone = phone,
                        AppointmentId = appt.Id,
                        BookingReference = appt.BookingReference,
                        Type = "AppointmentReminder",
                        TitleAr = "تذكير بموعدك القادم",
                        TitleEn = "Upcoming Appointment Reminder",
                        BodyAr = $"لديك موعد مؤكد في {appt.Clinic?.NameAr ?? "العيادة"} مع {appt.Doctor?.FullNameAr ?? "الطبيب"} بتاريخ {appt.AppointmentDate:yyyy-MM-dd} الساعة {appt.StartTime:hh\\:mm}",
                        BodyEn = $"Confirmed visit at {appt.Clinic?.NameEn ?? appt.Clinic?.NameAr ?? "Clinic"} on {appt.AppointmentDate:yyyy-MM-dd} at {appt.StartTime:hh\\:mm}",
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    });
                    added = true;
                }
            }
            if (added) await _db.SaveChangesAsync(ct);
        }

        var items = await _db.PatientNotifications
            .AsNoTracking()
            .Where(n => n.PatientPhone == phone)
            .OrderByDescending(n => n.CreatedAt)
            .Take(50)
            .Select(n => new
            {
                n.Id,
                n.AppointmentId,
                n.BookingReference,
                n.Type,
                n.TitleAr,
                n.TitleEn,
                n.BodyAr,
                n.BodyEn,
                n.IsRead,
                n.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPatch("notifications/{id:int}/read")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        var phone = GetPatientPhone();
        if (string.IsNullOrWhiteSpace(phone)) return Unauthorized();

        var item = await _db.PatientNotifications.FirstOrDefaultAsync(n => n.Id == id && n.PatientPhone == phone, ct);
        if (item == null) return NotFound();

        item.IsRead = true;
        await _db.SaveChangesAsync(ct);
        return Ok(new { item.Id, item.IsRead });
    }

    [HttpPatch("notifications/read-all")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var phone = GetPatientPhone();
        if (string.IsNullOrWhiteSpace(phone)) return Unauthorized();

        var unread = await _db.PatientNotifications
            .Where(n => n.PatientPhone == phone && !n.IsRead)
            .ToListAsync(ct);

        foreach (var n in unread)
            n.IsRead = true;

        if (unread.Count > 0)
            await _db.SaveChangesAsync(ct);

        return Ok(new { updated = unread.Count });
    }

    [HttpPost("device-token")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<IActionResult> RegisterDeviceToken([FromBody] RegisterDeviceTokenRequest req, CancellationToken ct)
    {
        var id = GetPatientId();
        if (id == null) return Unauthorized();

        var acc = await _db.PatientAccounts.FirstOrDefaultAsync(p => p.Id == id.Value && p.IsActive, ct);
        if (acc == null) return NotFound();

        acc.FcmDeviceToken = string.IsNullOrWhiteSpace(req.DeviceToken) ? null : req.DeviceToken.Trim();
        acc.UpdatedAt = _timeProvider.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Ok(new { registered = acc.FcmDeviceToken != null });
    }

    [HttpPost("account/delete")]
    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    public async Task<IActionResult> DeleteAccount([FromBody] DeletePatientAccountRequest req, CancellationToken ct)
    {
        var id = GetPatientId();
        if (id == null) return Unauthorized();

        var acc = await _db.PatientAccounts.FirstOrDefaultAsync(p => p.Id == id.Value, ct);
        if (acc == null || !acc.IsActive) return NotFound(new { message = "الحساب غير موجود أو موقوف بالفعل" });

        if (!_passwords.VerifyAndNeedsRehash(req.CurrentPassword, acc.PasswordHash, out _))
            return Unauthorized(new { message = "كلمة المرور الحالية غير صحيحة" });

        var utcNow = _timeProvider.UtcNow;
        acc.IsActive = false;
        acc.Email = null;
        acc.FcmDeviceToken = null;
        acc.NotificationsEnabled = false;
        acc.UpdatedAt = utcNow;
        await _db.SaveChangesAsync(ct);

        await _tokens.RevokeAllSessionsForActorAsync(SecurityActorTypes.Patient, acc.Id, "PatientRequestedAccountDeletion", ct: ct);
        await _audit.LogHttpActorAsync(
            "PatientAccountDeleted",
            "PatientAccount",
            acc.Id.ToString(),
            "Success",
            details: new { reason = string.IsNullOrWhiteSpace(req.Reason) ? "UserRequested" : req.Reason.Trim() },
            ct: ct);

        return Ok(new { message = "تم حذف الحساب وإبطال جميع الجلسات بنجاح" });
    }
}
