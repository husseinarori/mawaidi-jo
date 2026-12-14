using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Admin;

public class AdminPatientsAndAppointmentsController : AdminControllerBase
{
    private readonly AppDbContext _db;
    private readonly IBookingTransactionService _bookingTx;
    private readonly IAuditLogService _audit;

    public AdminPatientsAndAppointmentsController(
        AppDbContext db,
        IBookingTransactionService bookingTx,
        IAuditLogService audit)
    {
        _db = db;
        _bookingTx = bookingTx;
        _audit = audit;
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

        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 500);

        // Aggregate summary counts in SQL before hydrating latest patient names & block status
        var pagedAgg = await query
            .GroupBy(a => a.PatientPhone)
            .Select(g => new
            {
                PatientPhone = g.Key,
                TotalAppointments = g.Count(),
                CompletedCount = g.Count(x => x.Status == AppointmentStatus.Completed),
                CancelledCount = g.Count(x =>
                    x.Status == AppointmentStatus.CancelledByPatient ||
                    x.Status == AppointmentStatus.CancelledByClinic ||
                    x.Status == AppointmentStatus.RejectedByClinic),
                NoShowCount = g.Count(x => x.Status == AppointmentStatus.NoShow),
                LastAppointmentDate = g.Max(x => (DateOnly?)x.AppointmentDate),
                LatestId = g.Max(x => x.Id)
            })
            .OrderByDescending(x => x.NoShowCount >= 2)
            .ThenByDescending(x => x.TotalAppointments)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(ct);

        if (pagedAgg.Count == 0)
            return Ok(new List<PatientAdminSummaryDto>());

        var latestIds = pagedAgg.Select(x => x.LatestId).ToList();
        var phones = pagedAgg.Select(x => x.PatientPhone).ToList();

        var latestNames = (await _db.Appointments
            .AsNoTracking()
            .Where(a => latestIds.Contains(a.Id))
            .Select(a => new { a.Id, a.PatientName })
            .ToListAsync(ct))
            .ToDictionary(x => x.Id, x => x.PatientName);

        var blockedMap = (await _db.BlockedPatients
            .AsNoTracking()
            .Where(b => phones.Contains(b.PatientPhone))
            .ToListAsync(ct))
            .GroupBy(b => b.PatientPhone)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(x => x.ClinicId == null ? 0 : 1).ThenByDescending(x => x.BlockedAtUtc).First());

        var result = pagedAgg.Select(x =>
        {
            var isBlocked = blockedMap.TryGetValue(x.PatientPhone, out var blockInfo);
            return new PatientAdminSummaryDto(
                PatientPhone: x.PatientPhone,
                PatientName: latestNames.GetValueOrDefault(x.LatestId, ""),
                TotalAppointments: x.TotalAppointments,
                CompletedCount: x.CompletedCount,
                CancelledCount: x.CancelledCount,
                NoShowCount: x.NoShowCount,
                IsHighRisk: x.NoShowCount >= 2,
                IsBlocked: isBlocked,
                BlockReason: blockInfo?.ReasonAr,
                LastAppointmentDate: x.LastAppointmentDate
            );
        }).ToList();

        return Ok(result);
    }

    [HttpPost("users/block")]
    public async Task<IActionResult> BlockPatient([FromBody] BlockPatientRequest req, CancellationToken ct)
    {
        var phone = PhoneNormalizer.NormalizeJordanPhone(req.PatientPhone ?? "");
        if (!PhoneNormalizer.IsValidJordanPhone(phone))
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
                DomainMappers.MapStatusAr(a.Status),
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
}
