using System.Security.Cryptography;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
[Authorize(Roles = "SuperAdmin")]
public class SuperAdminController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebhookQueue _webhookQueue;
    private readonly IBookingLifecycleService _lifecycle;

    public SuperAdminController(AppDbContext db, IWebhookQueue webhookQueue, IBookingLifecycleService lifecycle)
    {
        _db = db;
        _webhookQueue = webhookQueue;
        _lifecycle = lifecycle;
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

        var rawPassword = string.IsNullOrWhiteSpace(req.InitialPassword)
            ? $"Mwd@{RandomNumberGenerator.GetInt32(100000, 999999)}"
            : req.InitialPassword;

        var clinic = new Clinic
        {
            ClinicCode = code,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(rawPassword),
            AutoApproveBookings = req.AutoApproveBookings,
            MaxPatientsPerHour = Math.Clamp(req.MaxPatientsPerHour, 1, 12),
            NameAr = req.NameAr.Trim(),
            NameEn = req.NameEn?.Trim() ?? "",
            BioAr = req.BioAr?.Trim() ?? "",
            CityAreaId = req.CityAreaId,
            AddressAr = req.AddressAr.Trim(),
            GoogleMapsUrl = string.IsNullOrWhiteSpace(req.GoogleMapsUrl) ? null : req.GoogleMapsUrl.Trim(),
            Phone = req.Phone.Trim(),
            WebhookUrl = string.IsNullOrWhiteSpace(req.WebhookUrl) ? null : req.WebhookUrl.Trim(),
            IsActive = true,
            ApiKey = $"mawaidi_live_{Guid.NewGuid():N}",
            WebhookSecret = $"whsec_{Guid.NewGuid():N}"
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

        clinic.NameAr = req.NameAr.Trim();
        clinic.NameEn = req.NameEn?.Trim() ?? "";
        clinic.BioAr = req.BioAr?.Trim() ?? "";
        clinic.CityAreaId = req.CityAreaId;
        clinic.AddressAr = req.AddressAr.Trim();
        clinic.GoogleMapsUrl = string.IsNullOrWhiteSpace(req.GoogleMapsUrl) ? null : req.GoogleMapsUrl.Trim();
        clinic.Phone = req.Phone.Trim();
        clinic.IsActive = req.IsActive;
        clinic.AutoApproveBookings = req.AutoApproveBookings;
        clinic.MaxPatientsPerHour = Math.Clamp(req.MaxPatientsPerHour, 1, 12);
        clinic.WebhookUrl = string.IsNullOrWhiteSpace(req.WebhookUrl) ? null : req.WebhookUrl.Trim();

        await _db.SaveChangesAsync(ct);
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

        return Ok(new { clinic.Id, clinic.IsActive });
    }

    [HttpPost("clinics/{id:int}/reset-credentials")]
    public async Task<ActionResult<ResetClinicCredentialsResponse>> ResetClinicCredentials(int id, CancellationToken ct)
    {
        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (clinic == null)
            return NotFound(new { message = "العيادة غير موجودة" });

        var newPassword = $"Mwd@{RandomNumberGenerator.GetInt32(100000, 999999)}";
        clinic.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);

        var primaryOwner = await _db.ClinicUsers
            .FirstOrDefaultAsync(u => u.ClinicId == clinic.Id && u.Role == "ClinicOwner", ct);
        if (primaryOwner != null)
        {
            primaryOwner.PasswordHash = clinic.PasswordHash;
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

        var blockedMap = await _db.BlockedPatients
            .AsNoTracking()
            .ToDictionaryAsync(b => b.PatientPhone, ct);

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
        var phone = req.PatientPhone.Trim();
        if (string.IsNullOrWhiteSpace(phone))
            return BadRequest(new { message = "رقم الهاتف مطلوب" });

        var existing = await _db.BlockedPatients.FirstOrDefaultAsync(b => b.PatientPhone == phone, ct);
        if (existing == null)
        {
            _db.BlockedPatients.Add(new BlockedPatient
            {
                PatientPhone = phone,
                ReasonAr = string.IsNullOrWhiteSpace(req.ReasonAr) ? "حظر إداري من منصة مواعيدي" : req.ReasonAr.Trim()
            });
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new { message = "تم حظر رقم المريض بنجاح", phone });
    }

    [HttpDelete("users/block/{phone}")]
    public async Task<IActionResult> UnblockPatient(string phone, CancellationToken ct)
    {
        var decoded = Uri.UnescapeDataString(phone).Trim();
        var existing = await _db.BlockedPatients.FirstOrDefaultAsync(b => b.PatientPhone == decoded, ct);
        if (existing != null)
        {
            _db.BlockedPatients.Remove(existing);
            await _db.SaveChangesAsync(ct);
        }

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
        var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (appt == null)
            return NotFound(new { message = "الموعد غير موجود" });

        if (!string.IsNullOrWhiteSpace(req.NoteAr))
            appt.ClinicDecisionNote = req.NoteAr.Trim();
        _lifecycle.RecordTransition(appt, req.NewStatus, StatusActorRole.SuperAdmin, User.Identity?.Name ?? "SuperAdmin", "AdminStatusOverride", req.NoteAr);

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.admin_updated"), ct);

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
}
