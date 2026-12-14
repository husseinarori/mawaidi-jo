using System.Security.Cryptography;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Admin;

public class AdminClinicsController : AdminControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPasswordSecurityService _passwords;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;

    public AdminClinicsController(
        AppDbContext db,
        IPasswordSecurityService passwords,
        ITokenAndSessionService tokens,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
        _timeProvider = timeProvider;
    }

    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview(CancellationToken ct)
    {
        var totalClinics = await _db.Clinics.CountAsync(ct);
        var activeClinics = await _db.Clinics.CountAsync(c => c.IsActive, ct);
        var totalAppointments = await _db.Appointments.CountAsync(ct);
        var failedWebhooks = await _db.WebhookDeliveryLogs.CountAsync(l => !l.IsSuccess, ct);

        var recentAppointments = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
            .OrderByDescending(a => a.Id)
            .Take(10)
            .Select(a => new AdminAppointmentItemDto(
                a.Id,
                a.BookingReference,
                a.ClinicId,
                a.Clinic != null ? a.Clinic.NameAr : "",
                a.DoctorId,
                a.Doctor != null ? a.Doctor.FullNameAr : "",
                a.PatientName,
                a.PatientPhone,
                a.AppointmentDate,
                a.StartTime.ToString(@"hh\:mm"),
                a.EndTime.ToString(@"hh\:mm"),
                a.Status,
                DomainMappers.MapStatusAr(a.Status),
                a.ClinicDecisionNote
            ))
            .ToListAsync(ct);

        return Ok(new
        {
            totalClinics,
            activeClinics,
            totalAppointments,
            failedWebhooks,
            recentAppointments
        });
    }

    [HttpGet("clinics")]
    public async Task<ActionResult<List<AdminClinicListItemDto>>> GetClinics(CancellationToken ct)
    {
        var clinics = await _db.Clinics
            .AsNoTracking()
            .AsSplitQuery()
            .Include(c => c.CityArea)
            .Include(c => c.Doctors)
            .Include(c => c.Appointments)
            .OrderByDescending(c => c.Id)
            .Select(c => new AdminClinicListItemDto(
                c.Id,
                c.ClinicCode,
                c.NameAr,
                c.NameEn,
                c.BioAr,
                c.CityAreaId,
                c.CityArea != null ? c.CityArea.GovernorateAr : "",
                c.CityArea != null ? c.CityArea.AreaAr : "",
                c.AddressAr,
                c.GoogleMapsUrl,
                c.Phone,
                c.Rating,
                c.IsActive,
                c.AutoApproveBookings,
                c.MaxPatientsPerHour,
                c.WebhookUrl,
                c.Doctors.Count,
                c.Appointments.Count
            ))
            .ToListAsync(ct);

        return Ok(clinics);
    }

    [HttpPost("clinics")]
    public async Task<IActionResult> CreateClinic([FromBody] CreateSuperAdminClinicRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.NameAr))
            return BadRequest(new { message = "يرجى إدخال اسم العيادة باللغة العربية" });

        if (string.IsNullOrWhiteSpace(req.AddressAr))
            return BadRequest(new { message = "يرجى إدخال العنوان التفصيلي للعيادة" });

        if (string.IsNullOrWhiteSpace(req.Phone) || req.Phone.Trim().Length < 7 || req.Phone.Trim().Length > 30)
            return BadRequest(new { message = "يرجى إدخال رقم هاتف صحيح للعيادة" });

        if (!await _db.CityAreas.AnyAsync(a => a.Id == req.CityAreaId, ct))
            return BadRequest(new { message = "المنطقة المختارة غير موجودة" });

        var code = string.IsNullOrWhiteSpace(req.ClinicCode)
            ? $"CLN-{RandomNumberGenerator.GetInt32(1001, 9999)}"
            : req.ClinicCode.Trim().ToUpperInvariant();

        if (code.Length > 50)
            return BadRequest(new { message = "رمز العيادة طويل جداً (الحد الأقصى 50 حرفاً)" });

        if (req.NameAr.Trim().Length > 200 || (req.NameEn?.Trim().Length ?? 0) > 200)
            return BadRequest(new { message = "اسم العيادة يتجاوز الحد المسموح (200 حرف)" });

        if (req.AddressAr.Trim().Length > 300)
            return BadRequest(new { message = "العنوان يتجاوز الحد المسموح (300 حرف)" });

        if (await _db.Clinics.AnyAsync(c => c.ClinicCode.ToUpper() == code, ct))
            return Conflict(new { message = "رمز العيادة مستخدم مسبقاً" });

        string rawPassword;
        if (string.IsNullOrWhiteSpace(req.InitialPassword))
        {
            rawPassword = GenerateHighEntropyPassword();
        }
        else
        {
            var strength = _passwords.ValidatePasswordStrength(req.InitialPassword);
            if (!strength.IsValid)
                return BadRequest(new { message = strength.ErrorMessageAr });
            rawPassword = req.InitialPassword;
        }

        var mapsCheck = UrlSecurityValidator.ValidateGoogleMapsUrl(req.GoogleMapsUrl);
        if (!mapsCheck.IsValid)
            return BadRequest(new { message = mapsCheck.ErrorMessageAr });

        var webhookCheck = UrlSecurityValidator.ValidateWebhookUrl(req.WebhookUrl);
        if (!webhookCheck.IsValid)
            return BadRequest(new { message = webhookCheck.ErrorMessageAr });

        var passwordHash = _passwords.HashPassword(rawPassword);
        var rawApiKey = $"mawaidi_live_{Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()}";
        var apiKeyHash = TokenAndSessionService.ComputeSha256Hex(rawApiKey);

        var clinic = new Clinic
        {
            ClinicCode = code,
            PasswordHash = passwordHash,
            AutoApproveBookings = req.AutoApproveBookings,
            MaxPatientsPerHour = Math.Clamp(req.MaxPatientsPerHour, 1, 12),
            NameAr = req.NameAr.Trim(),
            NameEn = req.NameEn?.Trim() ?? "",
            BioAr = req.BioAr?.Trim() ?? "",
            CityAreaId = req.CityAreaId,
            AddressAr = req.AddressAr.Trim(),
            GoogleMapsUrl = mapsCheck.NormalizedUrl,
            Phone = req.Phone.Trim(),
            WebhookUrl = webhookCheck.NormalizedUrl,
            IsActive = true,
            ApiKey = $"hashed_{code}_{rawApiKey[..16]}",
            ApiKeyHash = apiKeyHash,
            WebhookSecret = $"whsec_{Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()}"
        };

        _db.Clinics.Add(clinic);
        await _db.SaveChangesAsync(ct);

        _db.ClinicUsers.Add(new ClinicUser
        {
            ClinicId = clinic.Id,
            FullName = clinic.NameAr,
            UsernameOrEmail = clinic.ClinicCode,
            PasswordHash = clinic.PasswordHash,
            Role = "ClinicOwner",
            IsActive = true
        });
        await _db.SaveChangesAsync(ct);

        await _audit.LogHttpActorAsync("ClinicCreated", "Clinic", clinic.Id.ToString(), "Success", clinic.Id, new { clinic.ClinicCode, clinic.NameAr }, ct);

        return Ok(new
        {
            clinic.Id,
            clinic.ClinicCode,
            initialPassword = rawPassword,
            clinic.NameAr,
            clinic.AutoApproveBookings,
            clinic.MaxPatientsPerHour
        });
    }

    [HttpPut("clinics/{id:int}")]
    public async Task<IActionResult> UpdateClinic(int id, [FromBody] UpdateSuperAdminClinicRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.NameAr))
            return BadRequest(new { message = "يرجى إدخال اسم العيادة باللغة العربية" });

        if (string.IsNullOrWhiteSpace(req.AddressAr))
            return BadRequest(new { message = "يرجى إدخال العنوان التفصيلي للعيادة" });

        if (string.IsNullOrWhiteSpace(req.Phone) || req.Phone.Trim().Length < 7 || req.Phone.Trim().Length > 30)
            return BadRequest(new { message = "يرجى إدخال رقم هاتف صحيح للعيادة" });

        if (!await _db.CityAreas.AnyAsync(a => a.Id == req.CityAreaId, ct))
            return BadRequest(new { message = "المنطقة المختارة غير موجودة" });

        if (req.NameAr.Trim().Length > 200 || (req.NameEn?.Trim().Length ?? 0) > 200 || req.AddressAr.Trim().Length > 300)
            return BadRequest(new { message = "أحد الحقول النصية يتجاوز الطول المسموح" });

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (clinic == null)
            return NotFound(new { message = "العيادة غير موجودة" });

        var mapsCheck = UrlSecurityValidator.ValidateGoogleMapsUrl(req.GoogleMapsUrl);
        if (!mapsCheck.IsValid)
            return BadRequest(new { message = mapsCheck.ErrorMessageAr });

        var webhookCheck = UrlSecurityValidator.ValidateWebhookUrl(req.WebhookUrl);
        if (!webhookCheck.IsValid)
            return BadRequest(new { message = webhookCheck.ErrorMessageAr });

        clinic.NameAr = req.NameAr.Trim();
        clinic.NameEn = req.NameEn?.Trim() ?? "";
        clinic.BioAr = req.BioAr?.Trim() ?? "";
        clinic.CityAreaId = req.CityAreaId;
        clinic.AddressAr = req.AddressAr.Trim();
        clinic.GoogleMapsUrl = mapsCheck.NormalizedUrl;
        clinic.Phone = req.Phone.Trim();
        clinic.IsActive = req.IsActive;
        clinic.AutoApproveBookings = req.AutoApproveBookings;
        clinic.MaxPatientsPerHour = Math.Clamp(req.MaxPatientsPerHour, 1, 12);
        clinic.WebhookUrl = webhookCheck.NormalizedUrl;

        await _db.SaveChangesAsync(ct);
        if (!clinic.IsActive)
            await _tokens.RevokeAllSessionsForClinicAsync(clinic.Id, "ClinicDisabled", ct);

        await _audit.LogHttpActorAsync("ClinicUpdated", "Clinic", clinic.Id.ToString(), "Success", clinic.Id, new { clinic.IsActive }, ct);
        return Ok(new { message = "تم تحديث بيانات العيادة بنجاح" });
    }

    [HttpPatch("clinics/{id:int}/toggle-active")]
    public async Task<IActionResult> ToggleClinicActive(int id, CancellationToken ct)
    {
        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (clinic == null)
            return NotFound(new { message = "العيادة غير موجودة" });

        clinic.IsActive = !clinic.IsActive;
        if (clinic.IsActive)
        {
            var hasActiveOwner = await _db.ClinicUsers.AnyAsync(u => u.ClinicId == clinic.Id && u.Role == "ClinicOwner" && u.IsActive, ct);
            if (!hasActiveOwner)
            {
                var primaryOwnerToEnable = await _db.ClinicUsers
                    .OrderBy(u => u.Id)
                    .FirstOrDefaultAsync(u => u.ClinicId == clinic.Id && u.Role == "ClinicOwner", ct);
                if (primaryOwnerToEnable != null)
                    primaryOwnerToEnable.IsActive = true;
            }
        }
        await _db.SaveChangesAsync(ct);

        if (!clinic.IsActive)
            await _tokens.RevokeAllSessionsForClinicAsync(clinic.Id, "ClinicDisabled", ct);

        await _audit.LogHttpActorAsync("ClinicActiveToggled", "Clinic", clinic.Id.ToString(), "Success", clinic.Id, new { clinic.IsActive }, ct);
        return Ok(new { clinic.Id, clinic.IsActive });
    }

    [HttpPost("clinics/{id:int}/reset-credentials")]
    public async Task<ActionResult<ResetClinicCredentialsResponse>> ResetClinicCredentials(int id, CancellationToken ct)
    {
        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (clinic == null)
            return NotFound(new { message = "العيادة غير موجودة" });

        var newPassword = GenerateHighEntropyPassword();
        clinic.PasswordHash = _passwords.HashPassword(newPassword);

        var primaryOwner = await _db.ClinicUsers
            .FirstOrDefaultAsync(u => u.ClinicId == clinic.Id && u.Role == "ClinicOwner", ct);
        if (primaryOwner != null)
        {
            primaryOwner.PasswordHash = clinic.PasswordHash;
            primaryOwner.PasswordChangedAtUtc = _timeProvider.UtcNow;
            primaryOwner.IsActive = clinic.IsActive;
        }
        else
        {
            _db.ClinicUsers.Add(new ClinicUser
            {
                ClinicId = clinic.Id,
                FullName = clinic.NameAr,
                UsernameOrEmail = clinic.ClinicCode,
                PasswordHash = clinic.PasswordHash,
                Role = "ClinicOwner",
                IsActive = clinic.IsActive
            });
        }

        await _db.SaveChangesAsync(ct);
        if (primaryOwner != null)
            await _tokens.RevokeAllSessionsForActorAsync(SecurityActorTypes.ClinicUser, primaryOwner.Id, "CredentialsResetByAdmin", ct: ct);

        await _audit.LogHttpActorAsync("ClinicCredentialsReset", "Clinic", clinic.Id.ToString(), "Success", clinic.Id, ct: ct);

        return Ok(new ResetClinicCredentialsResponse(
            ClinicId: clinic.Id,
            ClinicCode: clinic.ClinicCode,
            NewPassword: newPassword
        ));
    }

    private static string GenerateHighEntropyPassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!@#$";
        var bytes = RandomNumberGenerator.GetBytes(12);
        var chars = new char[12];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = alphabet[bytes[i] % alphabet.Length];
        return $"Mwd!{new string(chars)}9a";
    }
}
