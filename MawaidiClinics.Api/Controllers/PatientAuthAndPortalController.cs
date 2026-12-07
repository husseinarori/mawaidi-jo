using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/patient")]
public class PatientAuthAndPortalController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public PatientAuthAndPortalController(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    private static string NormalizeJordanPhone(string raw)
    {
        var p = Regex.Replace((raw ?? "").Trim(), @"[\s\-()]", "");
        if (p.StartsWith("+962"))
            p = "0" + p[4..];
        else if (p.StartsWith("00962"))
            p = "0" + p[5..];
        else if (p.StartsWith("962") && p.Length >= 12)
            p = "0" + p[3..];
        return p;
    }

    private static bool IsValidJordanPhone(string phone) =>
        Regex.IsMatch(phone, @"^07[789]\d{7}$");

    private string? GetPatientPhone() => User.FindFirst("patientPhone")?.Value;

    private int? GetPatientId() =>
        int.TryParse(User.FindFirst("patientId")?.Value, out var id) ? id : null;

    private static DateOnly GetJordanToday()
    {
        foreach (var id in new[] { "Jordan Standard Time", "Asia/Amman" })
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(id);
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
            }
            catch { }
        }
        return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
    }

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

    private string GeneratePatientJwt(PatientAccount acc)
    {
        var jwtKey = _config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 16)
            throw new InvalidOperationException("Jwt:Key is not configured.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, acc.Id.ToString()),
            new Claim("patientId", acc.Id.ToString()),
            new Claim("patientPhone", acc.Phone),
            new Claim(ClaimTypes.Name, acc.FullName),
            new Claim(ClaimTypes.Role, "Patient")
        };

        var token = new JwtSecurityToken(
            issuer: "MawaidiClinics.Api",
            audience: "MawaidiPatientApp",
            claims: claims,
            expires: DateTime.UtcNow.AddDays(14),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [HttpPost("auth/register")]
    public async Task<ActionResult<PatientAuthResponse>> Register([FromBody] PatientRegisterRequest req, CancellationToken ct)
    {
        var phone = NormalizeJordanPhone(req.Phone);
        if (!IsValidJordanPhone(phone))
            return BadRequest(new { message = "رقم الهاتف الأردني غير صالح (يجب أن يبدأ بـ 077 أو 078 أو 079)" });

        if (await _db.PatientAccounts.AnyAsync(p => p.Phone == phone, ct))
            return Conflict(new { message = "رقم الهاتف مسجل مسبقاً، يمكنك تسجيل الدخول مباشرة" });

        var lang = string.Equals(req.PreferredLanguage, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
        var acc = new PatientAccount
        {
            FullName = req.FullName.Trim(),
            Phone = phone,
            Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            PreferredLanguage = lang,
            NotificationsEnabled = true
        };

        _db.PatientAccounts.Add(acc);
        await _db.SaveChangesAsync(ct);

        var token = GeneratePatientJwt(acc);
        var profile = await BuildProfileDtoAsync(acc, ct);
        return Ok(new PatientAuthResponse(token, profile));
    }

    [HttpPost("auth/login")]
    public async Task<ActionResult<PatientAuthResponse>> Login([FromBody] PatientLoginRequest req, CancellationToken ct)
    {
        var phone = NormalizeJordanPhone(req.Phone);
        var acc = await _db.PatientAccounts.FirstOrDefaultAsync(p => p.Phone == phone, ct);
        if (acc == null || !BCrypt.Net.BCrypt.Verify(req.Password, acc.PasswordHash))
            return Unauthorized(new { message = "رقم الهاتف أو كلمة المرور غير صحيحة" });

        var token = GeneratePatientJwt(acc);
        var profile = await BuildProfileDtoAsync(acc, ct);
        return Ok(new PatientAuthResponse(token, profile));
    }

    [HttpGet("profile")]
    [Authorize(Roles = "Patient")]
    public async Task<ActionResult<PatientProfileDto>> GetProfile(CancellationToken ct)
    {
        var id = GetPatientId();
        if (id == null) return Unauthorized();

        var acc = await _db.PatientAccounts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id.Value, ct);
        if (acc == null) return NotFound();

        return Ok(await BuildProfileDtoAsync(acc, ct));
    }

    [HttpPut("profile")]
    [Authorize(Roles = "Patient")]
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
    [Authorize(Roles = "Patient")]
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
            .Include(c => c.CityArea)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Schedules)
            .Where(c => c.IsActive && favClinicIds.Contains(c.Id))
            .ToListAsync(ct);

        var dtoList = clinics
            .OrderBy(c => favClinicIds.IndexOf(c.Id))
            .Select(c => PatientBookingController.ToClinicSummaryDto(c))
            .ToList();

        return Ok(dtoList);
    }

    [HttpPost("favorites/{clinicId:int}")]
    [Authorize(Roles = "Patient")]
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
    [Authorize(Roles = "Patient")]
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
    [Authorize(Roles = "Patient")]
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
    [Authorize(Roles = "Patient")]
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
    [Authorize(Roles = "Patient")]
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
}
