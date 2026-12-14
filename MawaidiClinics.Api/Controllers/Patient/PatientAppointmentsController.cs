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

namespace MawaidiClinics.Api.Controllers.Patient;

[ApiController]
[Route("api/v1")]
public class PatientAppointmentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IBookingTransactionService _bookingTx;
    private readonly IAuditLogService? _audit;

    public PatientAppointmentsController(
        AppDbContext db,
        IBookingTransactionService bookingTx,
        IAuditLogService? audit = null)
    {
        _db = db;
        _bookingTx = bookingTx;
        _audit = audit;
    }

    private async Task<bool> IsOwnedByPatientAsync(
        string apptPhone,
        int? apptAccountId,
        string callerPhone,
        int? callerId,
        string entityId,
        int? clinicId,
        string endpoint,
        CancellationToken ct)
    {
        if (string.Equals(apptPhone, callerPhone, StringComparison.Ordinal) &&
            (!apptAccountId.HasValue || apptAccountId == callerId))
        {
            return true;
        }

        if (_audit != null)
        {
            await _audit.LogHttpActorAsync(
                "CrossPatientIdorBlocked", "Appointment", entityId, "Denied",
                overrideClinicId: clinicId, details: new { endpoint }, ct: ct);
        }
        return false;
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.BookingWrite)]
    [HttpPost("appointments")]
    public async Task<ActionResult<AppointmentResponseDto>> CreateAppointment(
        [FromBody] CreateAppointmentRequest request,
        CancellationToken ct)
    {
        int? patientAccountId = null;
        var isAuthPatient = false;
        var effectiveRequest = request;

        if (User.Identity?.IsAuthenticated == true &&
            string.Equals(User.GetActorType(), SecurityActorTypes.Patient, StringComparison.Ordinal))
        {
            var claimPhone = PhoneNormalizer.NormalizeJordanPhone(User.GetPatientPhone());
            patientAccountId = User.GetPatientId();
            if (!string.IsNullOrWhiteSpace(claimPhone) && patientAccountId.HasValue)
            {
                isAuthPatient = true;
                var submittedPhone = PhoneNormalizer.NormalizeJordanPhone(request.PatientPhone);
                if (!string.IsNullOrWhiteSpace(submittedPhone) &&
                    !string.Equals(submittedPhone, claimPhone, StringComparison.Ordinal))
                {
                    return Forbid();
                }
                effectiveRequest = request with { PatientPhone = claimPhone };
            }
        }

        var idempotencyKey = Request.Headers["X-Idempotency-Key"].FirstOrDefault();
        var result = await _bookingTx.CreatePatientBookingAsync(
            effectiveRequest,
            ct,
            idempotencyKey,
            patientAccountId,
            isAuthPatient);

        if (!result.Success)
            return StatusCode(result.HttpStatusCode, new { error = result.ErrorCode, message = result.ErrorMessageAr });

        var dto = result.Data!;
        if (result.HttpStatusCode == StatusCodes.Status200OK)
            return Ok(dto);

        return CreatedAtAction(nameof(GetByReference), new { reference = dto.BookingReference }, dto);
    }

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    [HttpGet("appointments/by-phone")]
    public async Task<ActionResult<List<AppointmentResponseDto>>> GetByPhone(
        [FromQuery] string? phone,
        CancellationToken ct)
    {
        var callerPhone = PhoneNormalizer.NormalizeJordanPhone(User.GetPatientPhone());
        if (string.IsNullOrWhiteSpace(callerPhone))
            return Unauthorized();

        var requested = string.IsNullOrWhiteSpace(phone) ? callerPhone : PhoneNormalizer.NormalizeJordanPhone(phone);
        if (!string.Equals(requested, callerPhone, StringComparison.Ordinal))
        {
            if (_audit != null)
            {
                await _audit.LogHttpActorAsync(
                    "CrossPatientIdorBlocked", "Appointment", requested, "Denied",
                    details: new { endpoint = "by-phone" }, ct: ct);
            }
            return Forbid();
        }

        var callerId = User.GetPatientId();
        var items = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.PatientPhone == callerPhone && (!a.PatientAccountId.HasValue || a.PatientAccountId == callerId))
            .ToListAsync(ct);

        var result = items
            .OrderByDescending(a => a.AppointmentDate)
            .ThenByDescending(a => a.StartTime)
            .Select(a =>
            {
                a.BookingReference ??= "";
                a.PatientName ??= "";
                a.PatientPhone ??= callerPhone;
                return DomainMappers.ToAppointmentDto(
                    a,
                    a.Clinic?.NameAr ?? "",
                    a.Clinic?.GoogleMapsUrl,
                    a.Doctor?.FullNameAr ?? "",
                    a.Doctor?.Specialty?.NameAr ?? "");
            })
            .ToList();

        return Ok(result);
    }

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    [HttpGet("appointments/{reference}")]
    public async Task<ActionResult<AppointmentResponseDto>> GetByReference(string reference, CancellationToken ct)
    {
        var callerPhone = User.GetPatientPhone();
        if (string.IsNullOrWhiteSpace(callerPhone))
            return Unauthorized();

        var appt = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.BookingReference == reference, ct);

        if (appt == null)
            return NotFound(new { message = "لم يتم العثور على حجز بهذا الرقم المرجعي" });

        if (!await IsOwnedByPatientAsync(
                appt.PatientPhone, appt.PatientAccountId, callerPhone, User.GetPatientId(),
                appt.Id.ToString(), appt.ClinicId, "get-by-ref", ct))
        {
            return Forbid();
        }

        return Ok(DomainMappers.ToAppointmentDto(
            appt,
            appt.Clinic?.NameAr ?? "",
            appt.Clinic?.GoogleMapsUrl,
            appt.Doctor?.FullNameAr ?? "",
            appt.Doctor?.Specialty?.NameAr ?? ""));
    }

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    [HttpGet("appointments/{reference}/details")]
    public async Task<IActionResult> GetAppointmentDetails(string reference, CancellationToken ct)
    {
        var callerPhone = User.GetPatientPhone();
        if (string.IsNullOrWhiteSpace(callerPhone))
            return Unauthorized();

        var appt = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.BookingReference == reference, ct);

        if (appt == null)
            return NotFound(new { message = "لم يتم العثور على حجز بهذا الرقم المرجعي" });

        if (!await IsOwnedByPatientAsync(
                appt.PatientPhone, appt.PatientAccountId, callerPhone, User.GetPatientId(),
                appt.Id.ToString(), appt.ClinicId, "details", ct))
        {
            return Forbid();
        }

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

        return Ok(new
        {
            appt.Id,
            appt.BookingReference,
            appt.ClinicId,
            clinicNameAr = appt.Clinic?.NameAr ?? "",
            clinicNameEn = appt.Clinic?.NameEn ?? "",
            clinicAddressAr = appt.Clinic?.AddressAr ?? "",
            clinicPhone = appt.Clinic?.Phone ?? "",
            clinicGoogleMapsUrl = appt.Clinic?.GoogleMapsUrl,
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
            statusHistory = histories
        });
    }

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    [EnableRateLimiting(MawaidiRateLimitPolicies.BookingWrite)]
    [HttpPatch("appointments/{reference}/reschedule")]
    public async Task<ActionResult<AppointmentResponseDto>> Reschedule(
        string reference,
        [FromBody] RescheduleAppointmentRequest request,
        CancellationToken ct)
    {
        var callerPhone = User.GetPatientPhone();
        if (string.IsNullOrWhiteSpace(callerPhone))
            return Unauthorized();

        var owner = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.BookingReference == reference)
            .Select(a => new { a.PatientPhone, a.PatientAccountId })
            .FirstOrDefaultAsync(ct);

        if (owner != null && !await IsOwnedByPatientAsync(
                owner.PatientPhone, owner.PatientAccountId, callerPhone, User.GetPatientId(),
                reference, null, "reschedule", ct))
        {
            return Forbid();
        }

        var result = await _bookingTx.RescheduleByPatientAsync(reference, request, ct);
        if (!result.Success)
            return StatusCode(result.HttpStatusCode, new { error = result.ErrorCode, message = result.ErrorMessageAr });

        return Ok(result.Data!);
    }

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    [EnableRateLimiting(MawaidiRateLimitPolicies.BookingWrite)]
    [HttpPatch("appointments/{reference}/cancel")]
    public async Task<ActionResult<AppointmentResponseDto>> Cancel(string reference, CancellationToken ct)
    {
        var callerPhone = User.GetPatientPhone();
        if (string.IsNullOrWhiteSpace(callerPhone))
            return Unauthorized();

        var owner = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.BookingReference == reference)
            .Select(a => new { a.PatientPhone, a.PatientAccountId })
            .FirstOrDefaultAsync(ct);

        if (owner != null && !await IsOwnedByPatientAsync(
                owner.PatientPhone, owner.PatientAccountId, callerPhone, User.GetPatientId(),
                reference, null, "cancel", ct))
        {
            return Forbid();
        }

        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: null,
            bookingReference: reference,
            scopedClinicId: null,
            targetStatus: AppointmentStatus.CancelledByPatient,
            actorRole: StatusActorRole.Patient,
            changedBy: "Patient",
            source: "PatientPortal",
            reason: "CancelledByPatient",
            notes: null,
            webhookEventType: "appointment.cancelled",
            patientNotification: (
                "BookingCancelled",
                "تم إلغاء الموعد",
                "Appointment Cancelled",
                "تم إلغاء الحجز رقم {ref} بنجاح.",
                "Booking {ref} has been cancelled."),
            ct: ct);

        if (!res.Success)
        {
            return StatusCode(res.HttpStatusCode, new
            {
                error = res.ErrorCode,
                message = res.HttpStatusCode == StatusCodes.Status404NotFound
                    ? "الحجز غير موجود"
                    : (res.ErrorMessageAr ?? "لا يمكن إلغاء هذا الموعد في حالته الحالية")
            });
        }

        var appt = res.Data!;
        return Ok(DomainMappers.ToAppointmentDto(
            appt,
            appt.Clinic?.NameAr ?? "",
            appt.Clinic?.GoogleMapsUrl,
            appt.Doctor?.FullNameAr ?? "",
            appt.Doctor?.Specialty?.NameAr ?? ""));
    }
}
