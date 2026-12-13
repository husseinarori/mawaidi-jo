using System.Security.Cryptography;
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
[Route("api/v1/admin")]
[Authorize(Policy = MawaidiPolicies.SuperAdminOnly)]
[EnableRateLimiting(MawaidiRateLimitPolicies.AdminApi)]
public class SuperAdminController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebhookQueue _webhookQueue;
    private readonly IBookingTransactionService _bookingTx;
    private readonly IPasswordSecurityService _passwords;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IOutboxService? _outbox;
    private readonly INotificationChannelRouter? _notificationChannels;

    public SuperAdminController(
        AppDbContext db,
        IWebhookQueue webhookQueue,
        IBookingTransactionService bookingTx,
        IPasswordSecurityService passwords,
        ITokenAndSessionService tokens,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider,
        IOutboxService? outbox = null,
        INotificationChannelRouter? notificationChannels = null)
    {
        _db = db;
        _webhookQueue = webhookQueue;
        _bookingTx = bookingTx;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
        _timeProvider = timeProvider;
        _outbox = outbox;
        _notificationChannels = notificationChannels;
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
                PatientBookingController.MapStatusAr(a.Status),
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
        var areaExists = await _db.CityAreas.AnyAsync(a => a.Id == req.CityAreaId, ct);
        if (!areaExists)
            return BadRequest(new { message = "المنطقة المختارة غير موجودة" });

        var code = string.IsNullOrWhiteSpace(req.ClinicCode)
            ? $"CLN-{RandomNumberGenerator.GetInt32(1001, 9999)}"
            : req.ClinicCode.Trim().ToUpperInvariant();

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
        {
            await _tokens.RevokeAllSessionsForClinicAsync(clinic.Id, "ClinicDisabled", ct);
        }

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

    [HttpGet("users")]
    public async Task<ActionResult<List<PatientAdminSummaryDto>>> GetPatients(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100,
        CancellationToken ct = default)
    {
        var query = _db.Appointments.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(a => a.PatientName.Contains(term) || a.PatientPhone.Contains(term));
        }

        var appointments = await query
            .Select(a => new
            {
                a.Id,
                a.PatientPhone,
                a.PatientName,
                a.Status,
                a.AppointmentDate
            })
            .ToListAsync(ct);

        var blockedRows = await _db.BlockedPatients
            .AsNoTracking()
            .ToListAsync(ct);
        var blockedMap = blockedRows
            .GroupBy(b => b.PatientPhone)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(x => x.ClinicId == null ? 0 : 1).ThenByDescending(x => x.BlockedAtUtc).First());

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 500);

        var grouped = appointments
            .GroupBy(a => a.PatientPhone)
            .Select(g =>
            {
                var latest = g.OrderByDescending(x => x.Id).First();
                var total = g.Count();
                var completed = g.Count(x => x.Status == AppointmentStatus.Completed);
                var cancelled = g.Count(x =>
                    x.Status == AppointmentStatus.CancelledByPatient ||
                    x.Status == AppointmentStatus.CancelledByClinic ||
                    x.Status == AppointmentStatus.RejectedByClinic);
                var noShows = g.Count(x => x.Status == AppointmentStatus.NoShow);
                var isBlocked = blockedMap.TryGetValue(g.Key, out var blockInfo);
                var lastDate = g.Max(x => (DateOnly?)x.AppointmentDate);

                return new PatientAdminSummaryDto(
                    PatientPhone: g.Key,
                    PatientName: latest.PatientName,
                    TotalAppointments: total,
                    CompletedCount: completed,
                    CancelledCount: cancelled,
                    NoShowCount: noShows,
                    IsHighRisk: noShows >= 2,
                    IsBlocked: isBlocked,
                    BlockReason: blockInfo?.ReasonAr,
                    LastAppointmentDate: lastDate
                );
            })
            .OrderByDescending(p => p.IsHighRisk)
            .ThenByDescending(p => p.TotalAppointments)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToList();

        return Ok(grouped);
    }

    [HttpPost("users/block")]
    public async Task<IActionResult> BlockPatient([FromBody] BlockPatientRequest req, CancellationToken ct)
    {
        var phone = PhoneNormalizer.NormalizeJordanPhone(req.PatientPhone ?? "");
        if (!System.Text.RegularExpressions.Regex.IsMatch(phone, @"^07[789]\d{7}$"))
            return BadRequest(new { message = "رقم الهاتف الأردني غير صالح" });

        var existing = await _db.BlockedPatients.FirstOrDefaultAsync(b => b.ClinicId == null && b.PatientPhone == phone, ct);
        if (existing == null)
        {
            _db.BlockedPatients.Add(new BlockedPatient
            {
                ClinicId = null,
                PatientPhone = phone,
                ReasonAr = string.IsNullOrWhiteSpace(req.ReasonAr) ? "حظر إداري من منصة مواعيدي" : req.ReasonAr.Trim()
            });
            await _db.SaveChangesAsync(ct);
        }

        await _audit.LogHttpActorAsync("AdminBlockedPatient", "BlockedPatient", phone, "Success", null, new { phone }, ct);
        return Ok(new { message = "تم حظر رقم المريض بنجاح", phone });
    }

    [HttpDelete("users/block/{phone}")]
    public async Task<IActionResult> UnblockPatient(string phone, CancellationToken ct)
    {
        var decoded = PhoneNormalizer.NormalizeJordanPhone(Uri.UnescapeDataString(phone));
        var existing = await _db.BlockedPatients.FirstOrDefaultAsync(b => b.ClinicId == null && b.PatientPhone == decoded, ct);
        if (existing != null)
        {
            _db.BlockedPatients.Remove(existing);
            await _db.SaveChangesAsync(ct);
        }

        await _audit.LogHttpActorAsync("AdminUnblockedPatient", "BlockedPatient", decoded, "Success", null, new { phone = decoded }, ct);
        return Ok(new { message = "تم فك الحظر عن رقم المريض", phone = decoded });
    }

    [HttpGet("appointments")]
    public async Task<ActionResult<List<AdminAppointmentItemDto>>> GetAllAppointments(
        [FromQuery] int? clinicId,
        [FromQuery] AppointmentStatus? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 200,
        CancellationToken ct = default)
    {
        var query = _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
            .AsQueryable();

        if (clinicId.HasValue && clinicId.Value > 0)
            query = query.Where(a => a.ClinicId == clinicId.Value);

        if (status.HasValue)
            query = query.Where(a => a.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(a =>
                a.BookingReference.Contains(term) ||
                a.PatientName.Contains(term) ||
                a.PatientPhone.Contains(term));
        }

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 500);

        var list = await query
            .OrderByDescending(a => a.AppointmentDate)
            .ThenByDescending(a => a.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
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
                PatientBookingController.MapStatusAr(a.Status),
                a.ClinicDecisionNote
            ))
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpPatch("appointments/{id:int}/status")]
    public async Task<IActionResult> ChangeAppointmentStatus(
        int id,
        [FromBody] AdminChangeAppointmentStatusRequest req,
        CancellationToken ct)
    {
        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: id,
            bookingReference: null,
            scopedClinicId: null,
            targetStatus: req.NewStatus,
            actorRole: StatusActorRole.SuperAdmin,
            changedBy: User.Identity?.Name ?? "SuperAdmin",
            source: "SuperAdmin",
            reason: "AdminStatusOverride",
            notes: req.NoteAr,
            clinicDecisionNote: string.IsNullOrWhiteSpace(req.NoteAr) ? null : req.NoteAr.Trim(),
            webhookEventType: "appointment.admin_updated",
            ct: ct);

        if (!res.Success)
            return StatusCode(res.HttpStatusCode, new { error = res.ErrorCode, message = res.ErrorMessageAr });

        var appt = res.Data!;
        return Ok(new { message = "تم تحديث حالة الموعد إدارياً", appt.Id, appt.Status });
    }

    [HttpGet("webhook-logs")]
    public async Task<ActionResult<List<AdminWebhookLogDto>>> GetWebhookLogs(
        [FromQuery] bool? failedOnly,
        CancellationToken ct)
    {
        var query = _db.WebhookDeliveryLogs
            .AsNoTracking()
            .Include(l => l.Clinic)
            .Include(l => l.Appointment)
            .AsQueryable();

        if (failedOnly == true)
            query = query.Where(l => !l.IsSuccess);

        var logs = await query
            .OrderByDescending(l => l.Id)
            .Take(100)
            .Select(l => new AdminWebhookLogDto(
                l.Id,
                l.ClinicId,
                l.Clinic != null ? l.Clinic.NameAr : "",
                l.AppointmentId,
                l.Appointment != null ? l.Appointment.BookingReference : "",
                l.EventType,
                l.ResponseStatusCode,
                l.ResponseBody,
                l.IsSuccess,
                l.AttemptCount,
                l.SentAt
            ))
            .ToListAsync(ct);

        return Ok(logs);
    }

    [HttpPost("webhook-logs/{id:int}/retry")]
    public async Task<IActionResult> RetryWebhookLog(int id, CancellationToken ct)
    {
        var log = await _db.WebhookDeliveryLogs.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (log == null)
            return NotFound(new { message = "سجل الإشعار غير موجود" });

        await _webhookQueue.EnqueueAsync(new WebhookJob(log.AppointmentId, log.EventType), ct);
        return Ok(new { message = "تمت إعادة إرسال الـ Webhook إلى الطابور الخلفي" });
    }

    [HttpGet("admins")]
    public async Task<IActionResult> GetSuperAdmins(CancellationToken ct)
    {
        var admins = await _db.SuperAdminAccounts
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Select(a => new
            {
                a.Id,
                a.Username,
                a.FullName,
                a.Email,
                a.IsActive,
                a.MustChangePassword,
                a.MfaEnabled,
                a.FailedLoginCount,
                a.LockoutEndUtc,
                a.LastLoginAtUtc,
                a.CreatedAt
            })
            .ToListAsync(ct);
        return Ok(admins);
    }

    [HttpPost("admins")]
    public async Task<IActionResult> CreateSuperAdmin([FromBody] CreateSuperAdminAccountRequest req, CancellationToken ct)
    {
        var username = req.Username.Trim();
        var lower = username.ToLowerInvariant();
        if (await _db.SuperAdminAccounts.AnyAsync(a => a.Username.ToLower() == lower, ct))
            return Conflict(new { message = "اسم المستخدم الإداري مستخدم مسبقاً" });

        var strength = _passwords.ValidatePasswordStrength(req.Password);
        if (!strength.IsValid)
            return BadRequest(new { message = strength.ErrorMessageAr });

        var admin = new SuperAdminAccount
        {
            Username = username,
            FullName = req.FullName.Trim(),
            Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim(),
            PasswordHash = _passwords.HashPassword(req.Password),
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = _timeProvider.UtcNow
        };

        _db.SuperAdminAccounts.Add(admin);
        await _db.SaveChangesAsync(ct);

        await _audit.LogHttpActorAsync("SuperAdminCreated", "SuperAdminAccount", admin.Id.ToString(), "Success", null, new { admin.Username }, ct);
        return Ok(new
        {
            admin.Id,
            admin.Username,
            admin.FullName,
            admin.Email,
            admin.IsActive,
            admin.MustChangePassword,
            admin.CreatedAt
        });
    }

    [HttpPatch("admins/{id:int}/status")]
    public async Task<IActionResult> ToggleSuperAdminStatus(
        int id,
        [FromBody] ToggleSuperAdminStatusRequest? req,
        CancellationToken ct)
    {
        var target = await _db.SuperAdminAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (target == null)
            return NotFound(new { message = "الحساب الإداري غير موجود" });

        var currentAdminId = User.GetActorNumericId();
        var nextState = req?.IsActive ?? !target.IsActive;
        if (currentAdminId.HasValue && currentAdminId.Value == target.Id && !nextState)
            return BadRequest(new { message = "لا يمكنك تعطيل حسابك الإداري أثناء تسجيل الدخول" });

        target.IsActive = nextState;
        await _db.SaveChangesAsync(ct);

        if (!target.IsActive)
            await _tokens.RevokeAllSessionsForActorAsync(SecurityActorTypes.SuperAdmin, target.Id, "SuperAdminDisabled", ct: ct);

        await _audit.LogHttpActorAsync("SuperAdminStatusChanged", "SuperAdminAccount", target.Id.ToString(), "Success", null, new { target.IsActive }, ct);
        return Ok(new { target.Id, target.Username, target.IsActive });
    }

    [HttpPost("sessions/{sessionId:guid}/revoke")]
    public async Task<IActionResult> AdminRevokeSession(Guid sessionId, CancellationToken ct)
    {
        var adminId = User.GetActorNumericId() ?? 0;
        var ok = await _tokens.RevokeSessionByIdAsync(sessionId, SecurityActorTypes.SuperAdmin, adminId, "RevokedBySuperAdmin", isSuperAdminOverride: true, ct: ct);
        if (!ok)
            return NotFound(new { message = "الجلسة غير موجودة" });

        return Ok(new { message = "تم إبطال الجلسة إدارياً", sessionId });
    }

    [HttpPost("clinic-users/{userId:int}/revoke-sessions")]
    public async Task<IActionResult> AdminRevokeClinicUserSessions(int userId, CancellationToken ct)
    {
        var count = await _tokens.RevokeAllSessionsForActorAsync(SecurityActorTypes.ClinicUser, userId, "RevokedBySuperAdmin", ct: ct);
        await _audit.LogHttpActorAsync("AdminRevokedUserSessions", "ClinicUser", userId.ToString(), "Success", null, new { revokedCount = count }, ct);
        return Ok(new { message = "تم إبطال جلسات المستخدم بنجاح", userId, revokedCount = count });
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? action,
        [FromQuery] string? actorType,
        [FromQuery] int? clinicId,
        [FromQuery] string? result,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(l => l.Action.Contains(action.Trim()));
        if (!string.IsNullOrWhiteSpace(actorType))
            query = query.Where(l => l.ActorType == actorType.Trim());
        if (clinicId.HasValue)
            query = query.Where(l => l.ClinicId == clinicId.Value);
        if (!string.IsNullOrWhiteSpace(result))
            query = query.Where(l => l.Result == result.Trim());
        if (fromUtc.HasValue)
            query = query.Where(l => l.TimestampUtc >= fromUtc.Value);
        if (toUtc.HasValue)
            query = query.Where(l => l.TimestampUtc <= toUtc.Value);

        var totalCount = await query.CountAsync(ct);
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 200);

        var items = await query
            .OrderByDescending(l => l.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(ct);

        return Ok(new { totalCount, page = safePage, pageSize = safeSize, items });
    }

    [HttpGet("outbox")]
    public async Task<IActionResult> GetOutboxMessages(
        [FromQuery] OutboxStatus? status,
        [FromQuery] string? eventType,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = _db.OutboxMessages.AsNoTracking().AsQueryable();
        if (status.HasValue)
            query = query.Where(m => m.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(eventType))
            query = query.Where(m => m.EventType == eventType.Trim());

        var totalCount = await query.CountAsync(ct);
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 200);

        var items = await query
            .OrderByDescending(m => m.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(m => new
            {
                m.Id,
                m.EventType,
                status = m.Status.ToString(),
                statusCode = (int)m.Status,
                m.RetryCount,
                m.CreatedAt,
                m.ProcessedAt,
                m.NextRetryAt,
                m.LastError,
                m.CorrelationId,
                m.IdempotencyKey
            })
            .ToListAsync(ct);

        var metrics = _outbox != null ? await _outbox.GetMetricsAsync(ct) : null;
        return Ok(new { totalCount, page = safePage, pageSize = safeSize, metrics, items });
    }

    [HttpPost("outbox/{id:long}/retry")]
    public async Task<IActionResult> RetryOutboxMessage(long id, CancellationToken ct)
    {
        if (_outbox == null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "خدمة Outbox غير مفعلة" });

        var ok = await _outbox.RetryMessageAsync(id, ct);
        if (!ok)
            return NotFound(new { message = "رسالة Outbox غير موجودة" });

        await _audit.LogHttpActorAsync("OutboxMessageRetryQueued", "OutboxMessage", id.ToString(), "Success", null, null, ct);
        return Ok(new { message = "تمت جدولة إعادة معالجة الرسالة", id });
    }

    [HttpGet("notifications/providers")]
    public IActionResult GetNotificationProvidersStatus()
    {
        var providers = _notificationChannels?.GetProvidersStatus() ?? Array.Empty<NotificationProviderStatusDto>();
        return Ok(new { providers });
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
