using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Portal;

public class PortalAppointmentsController : PortalControllerBase
{
    private readonly AppDbContext _db;
    private readonly IBookingTransactionService _bookingTx;
    private readonly IAuditLogService _audit;

    public PortalAppointmentsController(
        AppDbContext db,
        IBookingTransactionService bookingTx,
        IAuditLogService audit)
    {
        _db = db;
        _bookingTx = bookingTx;
        _audit = audit;
    }

    private static IActionResult TransitionError(BookingOperationResult<Appointment> res, string fallbackInvalidStateMsg)
        => StatusCodeError(res.HttpStatusCode, res.ErrorCode,
            res.HttpStatusCode == StatusCodes.Status404NotFound
                ? "الموعد غير موجود"
                : (res.ErrorMessageAr ?? fallbackInvalidStateMsg));

    private static ObjectResult StatusCodeError(int statusCode, string? errorCode, string message)
        => new(new { error = errorCode, message }) { StatusCode = statusCode };

    [HttpGet("appointments")]
    public async Task<IActionResult> GetAppointments([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        var query = _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.ClinicId == clinicId.Value);

        if (date.HasValue)
            query = query.Where(a => a.AppointmentDate == date.Value);

        var rawList = await query
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Take(500)
            .ToListAsync(ct);

        var apptIds = rawList.Select(a => a.Id).ToList();
        var historyReasons = apptIds.Count == 0
            ? new List<(int AppointmentId, string? Reason)>()
            : (await _db.AppointmentStatusHistories
                .AsNoTracking()
                .Where(h => apptIds.Contains(h.AppointmentId) && (h.Reason == "ManualClinicBooking" || h.Reason == "PatientCheckedIn"))
                .Select(h => new { h.AppointmentId, h.Reason })
                .ToListAsync(ct))
                .Select(h => (h.AppointmentId, h.Reason))
                .ToList();

        var manualIds = historyReasons.Where(h => h.Reason == "ManualClinicBooking").Select(h => h.AppointmentId).ToHashSet();
        var checkedInIds = historyReasons.Where(h => h.Reason == "PatientCheckedIn").Select(h => h.AppointmentId).ToHashSet();

        var items = rawList
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference ?? "",
                a.DoctorId,
                doctorNameAr = a.Doctor?.FullNameAr ?? "",
                doctorTitleAr = a.Doctor?.TitleAr ?? "",
                specialtyNameAr = a.Doctor?.Specialty?.NameAr ?? "",
                consultationFeeJod = a.Doctor?.ConsultationFeeJod ?? 0m,
                patientName = a.PatientName ?? "",
                patientPhone = a.PatientPhone ?? "",
                a.VisitType,
                visitTypeLabelAr = a.VisitType == VisitType.FollowUp ? "مراجعة" : "كشف جديد",
                patientNotes = a.PatientNotes,
                clinicDecisionNote = a.ClinicDecisionNote,
                proposedDate = a.ProposedDate,
                proposedStartTime = a.ProposedStartTime.HasValue ? a.ProposedStartTime.Value.ToString(@"hh\:mm") : null,
                appointmentDate = a.AppointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                endTime = a.EndTime.ToString(@"hh\:mm"),
                status = a.Status,
                statusLabelAr = DomainMappers.MapStatusAr(a.Status),
                a.ExternalClinicAppointmentId,
                bookingSource = manualIds.Contains(a.Id) ? "ManualClinic" : "OnlinePortal",
                isCheckedIn = checkedInIds.Contains(a.Id),
                integrationStatus = PortalDtoMappers.ResolveIntegrationStatus(a, clinic?.WebhookUrl),
                a.CreatedAt,
                a.UpdatedAt
            })
            .ToList();

        return Ok(items);
    }

    [HttpGet("appointments/{id:int}")]
    public async Task<IActionResult> GetAppointmentDetails(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        var appt = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);

        if (appt == null)
            return NotFound(new { message = "الموعد غير موجود" });

        var histories = await _db.AppointmentStatusHistories
            .AsNoTracking()
            .Where(h => h.AppointmentId == appt.Id)
            .OrderByDescending(h => h.ChangedAt)
            .ThenByDescending(h => h.Id)
            .Select(h => new
            {
                h.Id,
                h.PreviousStatus,
                previousStatusLabelAr = DomainMappers.MapStatusAr(h.PreviousStatus),
                h.NewStatus,
                newStatusLabelAr = DomainMappers.MapStatusAr(h.NewStatus),
                h.ChangedBy,
                h.ChangedAt,
                h.Reason,
                h.Notes,
                h.Source
            })
            .ToListAsync(ct);

        var webhookLogs = await _db.WebhookDeliveryLogs
            .AsNoTracking()
            .Where(w => w.AppointmentId == appt.Id && w.ClinicId == clinicId.Value)
            .OrderByDescending(w => w.SentAt)
            .Take(5)
            .Select(w => new
            {
                w.Id,
                w.EventType,
                w.ResponseStatusCode,
                w.IsSuccess,
                w.AttemptCount,
                w.SentAt
            })
            .ToListAsync(ct);

        return Ok(new
        {
            appt.Id,
            bookingReference = appt.BookingReference,
            appt.ClinicId,
            clinicNameAr = clinic?.NameAr ?? "",
            appt.DoctorId,
            doctorNameAr = appt.Doctor?.FullNameAr ?? "",
            doctorTitleAr = appt.Doctor?.TitleAr ?? "",
            specialtyNameAr = appt.Doctor?.Specialty?.NameAr ?? "",
            consultationFeeJod = appt.Doctor?.ConsultationFeeJod ?? 0m,
            appt.PatientName,
            appt.PatientPhone,
            appt.VisitType,
            visitTypeLabelAr = appt.VisitType == VisitType.FollowUp ? "مراجعة" : "كشف جديد",
            appt.PatientNotes,
            appt.ClinicDecisionNote,
            appt.ProposedDate,
            proposedStartTime = appt.ProposedStartTime?.ToString(@"hh\:mm"),
            appt.AppointmentDate,
            startTime = appt.StartTime.ToString(@"hh\:mm"),
            endTime = appt.EndTime.ToString(@"hh\:mm"),
            appt.Status,
            statusLabelAr = DomainMappers.MapStatusAr(appt.Status),
            appt.ExternalClinicAppointmentId,
            bookingSource = histories.Any(h => h.Reason == "ManualClinicBooking") ? "ManualClinic" : "OnlinePortal",
            isCheckedIn = histories.Any(h => h.Reason == "PatientCheckedIn"),
            integrationStatus = PortalDtoMappers.ResolveIntegrationStatus(appt, clinic?.WebhookUrl),
            appt.CreatedAt,
            appt.UpdatedAt,
            statusHistory = histories,
            webhookLogs
        });
    }

    [HttpPost("appointments/{id:int}/approve")]
    public async Task<IActionResult> ApproveAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        const string note = "تم تأكيد الموعد من قبل العيادة";
        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: id,
            bookingReference: null,
            scopedClinicId: clinicId.Value,
            targetStatus: AppointmentStatus.Confirmed,
            actorRole: StatusActorRole.ClinicAdmin,
            changedBy: GetActingUserLabel(),
            source: "ClinicPortal",
            reason: "ClinicApproved",
            notes: note,
            clinicDecisionNote: note,
            webhookEventType: "appointment.confirmed",
            patientNotification: (
                "BookingAccepted",
                "تم قبول وتأكيد موعدك",
                "Appointment Confirmed",
                "وافقت العيادة على موعدك رقم {ref} بتاريخ {date} الساعة {time}",
                "Clinic approved your booking {ref} for {date} at {time}"),
            ct: ct);

        if (!res.Success)
            return TransitionError(res, "لا يمكن تأكيد الموعد في حالته الحالية");

        var appt = res.Data!;
        return Ok(new { message = "تم قبول وتأكيد الموعد بنجاح", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/reject")]
    public async Task<IActionResult> RejectAppointment(int id, [FromBody] RejectAppointmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var note = string.IsNullOrWhiteSpace(req.ReasonAr)
            ? "تم رفض الموعد من قبل العيادة"
            : req.ReasonAr.Trim();

        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: id,
            bookingReference: null,
            scopedClinicId: clinicId.Value,
            targetStatus: AppointmentStatus.RejectedByClinic,
            actorRole: StatusActorRole.ClinicAdmin,
            changedBy: GetActingUserLabel(),
            source: "ClinicPortal",
            reason: "ClinicRejected",
            notes: note,
            clinicDecisionNote: note,
            webhookEventType: "appointment.rejected",
            patientNotification: (
                "BookingRejected",
                "تم رفض طلب الموعد",
                "Booking Request Declined",
                $"تم رفض الموعد {{ref}}: {note}",
                "Booking {ref} was declined."),
            ct: ct);

        if (!res.Success)
            return TransitionError(res, "لا يمكن رفض الموعد في حالته الحالية");

        var appt = res.Data!;
        return Ok(new { message = "تم رفض الموعد", appt.BookingReference, appt.Status, appt.ClinicDecisionNote });
    }

    [HttpPost("appointments/{id:int}/propose-reschedule")]
    public async Task<IActionResult> ProposeReschedule(int id, [FromBody] ProposeRescheduleRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var note = req.NoteAr?.Trim() ?? "اقترحت العيادة موعداً بديلاً";
        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: id,
            bookingReference: null,
            scopedClinicId: clinicId.Value,
            targetStatus: AppointmentStatus.RescheduleProposed,
            actorRole: StatusActorRole.ClinicAdmin,
            changedBy: GetActingUserLabel(),
            source: "ClinicPortal",
            reason: "ClinicProposedReschedule",
            notes: note,
            clinicDecisionNote: note,
            proposedDate: req.ProposedDate,
            proposedStartTime: req.ProposedStartTime,
            webhookEventType: "appointment.reschedule_proposed",
            patientNotification: (
                "AlternativeAppointment",
                "اقترحت العيادة موعداً بديلاً",
                "Alternative Slot Proposed",
                $"تقترح العيادة الموعد البديل {req.ProposedDate:yyyy-MM-dd} الساعة {req.ProposedStartTime:hh\\:mm} للحجز {{ref}}",
                $"Clinic proposed an alternative slot on {req.ProposedDate:yyyy-MM-dd} at {req.ProposedStartTime:hh\\:mm} for {{ref}}"),
            ct: ct);

        if (!res.Success)
            return TransitionError(res, "لا يمكن اقتراح موعد بديل لهذا الحجز");

        var appt = res.Data!;
        return Ok(new
        {
            message = "تم إرسال اقتراح الموعد البديل",
            appt.BookingReference,
            appt.ProposedDate,
            proposedStartTime = req.ProposedStartTime.ToString(@"hh\:mm")
        });
    }

    [EnableRateLimiting(MawaidiRateLimitPolicies.BookingWrite)]
    [HttpPost("appointments/{id:int}/reschedule")]
    public async Task<IActionResult> RescheduleAppointment(int id, [FromBody] PortalRescheduleRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var res = await _bookingTx.RescheduleByClinicAsync(clinicId.Value, id, GetActingUserLabel(), req, ct);
        if (!res.Success)
            return StatusCodeError(res.HttpStatusCode, res.ErrorCode, res.ErrorMessageAr ?? "تعذر إعادة جدولة الموعد");

        var appt = res.Data!;
        return Ok(new { message = "تم تعديل موعد الحجز بنجاح", appt.BookingReference, appt.AppointmentDate });
    }

    [HttpPost("appointments/{id:int}/check-in")]
    public async Task<IActionResult> CheckInAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var res = await _bookingTx.CheckInAsync(clinicId.Value, id, GetActingUserLabel(), ct);
        if (!res.Success)
            return StatusCodeError(res.HttpStatusCode, res.ErrorCode, res.ErrorMessageAr ?? "تعذر تسجيل الوصول");

        return Ok(new { message = "تم تسجيل وصول المريض بنجاح", res.Data!.BookingReference });
    }

    [HttpPost("appointments/{id:int}/complete")]
    public async Task<IActionResult> CompleteAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: id,
            bookingReference: null,
            scopedClinicId: clinicId.Value,
            targetStatus: AppointmentStatus.Completed,
            actorRole: StatusActorRole.ClinicAdmin,
            changedBy: GetActingUserLabel(),
            source: "ClinicPortal",
            reason: "ClinicCompleted",
            notes: "تم إتمام الزيارة الطبية",
            webhookEventType: "appointment.completed",
            patientNotification: (
                "BookingCompleted",
                "تم إتمام زيارتك الطبية",
                "Visit Completed",
                "شكراً لزيارتك، تم تسجيل اكتمال الموعد رقم {ref} بتاريخ {date}.",
                "Thank you for visiting. Booking {ref} on {date} has been marked completed."),
            ct: ct);

        if (!res.Success)
            return TransitionError(res, "لا يمكن إكمال الموعد في حالته الحالية");

        var appt = res.Data!;
        return Ok(new { message = "تم تسجيل اكتمال الموعد بنجاح", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/cancel")]
    public async Task<IActionResult> CancelAppointment(int id, [FromBody] CancelClinicAppointmentRequest? req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var note = string.IsNullOrWhiteSpace(req?.ReasonAr)
            ? "تم إلغاء الموعد من قبل العيادة"
            : req!.ReasonAr!.Trim();

        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: id,
            bookingReference: null,
            scopedClinicId: clinicId.Value,
            targetStatus: AppointmentStatus.CancelledByClinic,
            actorRole: StatusActorRole.ClinicAdmin,
            changedBy: GetActingUserLabel(),
            source: "ClinicPortal",
            reason: "CancelledByClinic",
            notes: note,
            clinicDecisionNote: note,
            webhookEventType: "appointment.cancelled",
            patientNotification: (
                "BookingCancelled",
                "تم إلغاء الموعد من العيادة",
                "Appointment Cancelled by Clinic",
                $"تم إلغاء الحجز {{ref}}: {note}",
                "Booking {ref} was cancelled by the clinic."),
            ct: ct);

        if (!res.Success)
            return TransitionError(res, "لا يمكن إلغاء الموعد في حالته الحالية");

        var appt = res.Data!;
        return Ok(new { message = "تم إلغاء الموعد من قبل العيادة", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/no-show")]
    public async Task<IActionResult> MarkNoShowAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: id,
            bookingReference: null,
            scopedClinicId: clinicId.Value,
            targetStatus: AppointmentStatus.NoShow,
            actorRole: StatusActorRole.ClinicAdmin,
            changedBy: GetActingUserLabel(),
            source: "ClinicPortal",
            reason: "PatientNoShow",
            notes: "لم يحضر المريض في الموعد المحدد",
            webhookEventType: "appointment.no_show",
            ct: ct);

        if (!res.Success)
            return TransitionError(res, "لا يمكن تسجيل عدم الحضور لهذا الموعد في حالته الحالية");

        var appt = res.Data!;
        return Ok(new { message = "تم تسجيل الموعد كـ لم يحضر", appt.BookingReference, appt.Status });
    }

    [EnableRateLimiting(MawaidiRateLimitPolicies.BookingWrite)]
    [HttpPost("appointments/manual")]
    public async Task<IActionResult> CreateManualAppointment([FromBody] ManualAppointmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var res = await _bookingTx.CreateManualClinicBookingAsync(clinicId.Value, GetActingUserLabel(), req, ct);
        if (!res.Success)
            return StatusCodeError(res.HttpStatusCode, res.ErrorCode, res.ErrorMessageAr ?? "تعذر تسجيل الحجز اليدوي");

        var appt = res.Data!;
        await _audit.LogHttpActorAsync("ManualAppointmentCreated", "Appointment", appt.Id.ToString(), "Success", clinicId, new { appt.BookingReference, appt.DoctorId }, ct);
        return CreatedAtAction(nameof(GetAppointments), new { date = appt.AppointmentDate }, new
        {
            message = "تم تسجيل الحجز اليدوي بنجاح",
            appt.Id,
            appt.BookingReference,
            appt.AppointmentDate,
            startTime = appt.StartTime.ToString(@"hh\:mm"),
            endTime = appt.EndTime.ToString(@"hh\:mm")
        });
    }
}
