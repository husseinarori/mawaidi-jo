using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1")]
public class PatientBookingController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISlotEngineService _slotEngine;
    private readonly IWebhookQueue _webhookQueue;

    public PatientBookingController(
        AppDbContext db,
        ISlotEngineService slotEngine,
        IWebhookQueue webhookQueue)
    {
        _db = db;
        _slotEngine = slotEngine;
        _webhookQueue = webhookQueue;
    }

    [HttpGet("locations")]
    public async Task<ActionResult<List<CityAreaDto>>> GetLocations(CancellationToken ct)
    {
        var items = await _db.CityAreas
            .OrderBy(a => a.GovernorateAr)
            .ThenBy(a => a.AreaAr)
            .Select(a => new CityAreaDto(a.Id, a.GovernorateAr, a.AreaAr))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpGet("specialties")]
    public async Task<ActionResult<List<SpecialtyDto>>> GetSpecialties(CancellationToken ct)
    {
        var items = await _db.Specialties
            .OrderBy(s => s.Id)
            .Select(s => new SpecialtyDto(s.Id, s.NameAr, s.NameEn, s.IconName))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpGet("clinics")]
    public async Task<ActionResult<List<ClinicSummaryDto>>> GetClinics(
        [FromQuery] string? governorate,
        [FromQuery] int? specialtyId,
        [FromQuery] string? search,
        [FromQuery] bool? openNow,
        CancellationToken ct)
    {
        var query = _db.Clinics
            .Include(c => c.CityArea)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Schedules)
            .Where(c => c.IsActive);

        if (!string.IsNullOrWhiteSpace(governorate))
        {
            var gov = governorate.Trim();
            query = query.Where(c => c.CityArea != null && c.CityArea.GovernorateAr.Contains(gov));
        }

        if (specialtyId.HasValue && specialtyId.Value > 0)
        {
            query = query.Where(c => c.Doctors.Any(d => d.IsActive && d.SpecialtyId == specialtyId.Value));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c =>
                c.NameAr.Contains(term) ||
                c.NameEn.Contains(term) ||
                c.BioAr.Contains(term) ||
                (c.CityArea != null && (c.CityArea.AreaAr.Contains(term) || c.CityArea.GovernorateAr.Contains(term))) ||
                c.Doctors.Any(d => d.IsActive && d.FullNameAr.Contains(term)));
        }

        var clinics = await query.OrderByDescending(c => c.Rating).ToListAsync(ct);

        var jordanNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, GetJordanTz());
        var todayDow = jordanNow.DayOfWeek;
        var nowTime = jordanNow.TimeOfDay;

        var result = clinics.Select(c =>
        {
            bool isOpen = c.Doctors.Any(d => d.Schedules.Any(s =>
                s.IsWorkingDay &&
                s.DayOfWeek == todayDow &&
                nowTime >= s.StartTime &&
                nowTime <= s.EndTime &&
                !(s.BreakStart.HasValue && s.BreakEnd.HasValue && nowTime >= s.BreakStart.Value && nowTime <= s.BreakEnd.Value)));

            return new ClinicSummaryDto(
                Id: c.Id,
                ClinicCode: c.ClinicCode,
                NameAr: c.NameAr,
                NameEn: c.NameEn,
                BioAr: c.BioAr,
                GovernorateAr: c.CityArea?.GovernorateAr ?? "",
                AreaAr: c.CityArea?.AreaAr ?? "",
                AddressAr: c.AddressAr,
                GoogleMapsUrl: c.GoogleMapsUrl,
                Phone: c.Phone,
                Rating: c.Rating,
                IsOpenNow: isOpen,
                AutoApproveBookings: c.AutoApproveBookings,
                DoctorsCount: c.Doctors.Count(d => d.IsActive)
            );
        }).ToList();

        if (openNow == true)
            result = result.Where(r => r.IsOpenNow).ToList();

        return Ok(result);
    }

    [HttpGet("clinics/{clinicId:int}/doctors")]
    public async Task<ActionResult<List<DoctorDto>>> GetClinicDoctors(
        int clinicId,
        [FromQuery] int? specialtyId,
        CancellationToken ct)
    {
        var query = _db.Doctors
            .Include(d => d.Clinic)
            .Include(d => d.Specialty)
            .Where(d => d.ClinicId == clinicId && d.IsActive);

        if (specialtyId.HasValue && specialtyId.Value > 0)
            query = query.Where(d => d.SpecialtyId == specialtyId.Value);

        var doctors = await query
            .Select(d => new DoctorDto(
                d.Id,
                d.ClinicId,
                d.Clinic != null ? d.Clinic.NameAr : "",
                d.SpecialtyId,
                d.Specialty != null ? d.Specialty.NameAr : "",
                d.FullNameAr,
                d.TitleAr,
                d.ConsultationFeeJod,
                d.SlotDurationMinutes
            ))
            .ToListAsync(ct);

        return Ok(doctors);
    }

    [HttpGet("doctors/{doctorId:int}/slots")]
    public async Task<ActionResult<List<TimeSlotDto>>> GetDoctorSlots(
        int doctorId,
        [FromQuery] DateOnly date,
        CancellationToken ct)
    {
        var exists = await _db.Doctors.AnyAsync(d => d.Id == doctorId && d.IsActive, ct);
        if (!exists)
            return NotFound(new { message = "الطبيب غير موجود" });

        var slots = await _slotEngine.GetSlotsForDoctorAsync(doctorId, date, ct);
        return Ok(slots);
    }

    [HttpPost("appointments")]
    public async Task<ActionResult<AppointmentResponseDto>> CreateAppointment(
        [FromBody] CreateAppointmentRequest request,
        CancellationToken ct)
    {
        var doctor = await _db.Doctors
            .Include(d => d.Clinic)
            .Include(d => d.Specialty)
            .FirstOrDefaultAsync(d => d.Id == request.DoctorId && d.ClinicId == request.ClinicId && d.IsActive, ct);

        if (doctor == null || doctor.Clinic == null || !doctor.Clinic.IsActive)
            return NotFound(new { message = "العيادة أو الطبيب غير متاح" });

        var slotDuration = TimeSpan.FromMinutes(Math.Max(10, doctor.SlotDurationMinutes));
        var endTime = request.StartTime + slotDuration;

        var isAvailable = await _slotEngine.IsSlotAvailableAsync(
            doctor.Id, request.AppointmentDate, request.StartTime, endTime, ct);

        if (!isAvailable)
            return Conflict(new { message = "عذراً، الموعد المختار غير متاح أو تم حجزه للتو." });

        var initialStatus = doctor.Clinic.AutoApproveBookings
            ? AppointmentStatus.Confirmed
            : AppointmentStatus.Pending;

        var appointment = new Appointment
        {
            BookingReference = GenerateBookingReference(),
            ClinicId = doctor.ClinicId,
            DoctorId = doctor.Id,
            PatientName = request.PatientName.Trim(),
            PatientPhone = request.PatientPhone.Trim(),
            VisitType = request.VisitType == 0 ? VisitType.NewVisit : request.VisitType,
            PatientNotes = string.IsNullOrWhiteSpace(request.PatientNotes) ? null : request.PatientNotes.Trim(),
            AppointmentDate = request.AppointmentDate,
            StartTime = request.StartTime,
            EndTime = endTime,
            Status = initialStatus
        };

        _db.Appointments.Add(appointment);
        await _db.SaveChangesAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appointment.Id, "appointment.created"), ct);

        var dto = ToAppointmentDto(appointment, doctor.Clinic.NameAr, doctor.Clinic.GoogleMapsUrl, doctor.FullNameAr, doctor.Specialty?.NameAr ?? "");
        return CreatedAtAction(nameof(GetByReference), new { reference = appointment.BookingReference }, dto);
    }

    [HttpGet("appointments/by-phone")]
    public async Task<ActionResult<List<AppointmentResponseDto>>> GetByPhone(
        [FromQuery] string phone,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return BadRequest(new { message = "رقم الهاتف مطلوب" });

        var normalized = phone.Trim();
        try
        {
            var items = await _db.Appointments
                .AsNoTracking()
                .Include(a => a.Clinic)
                .Include(a => a.Doctor)
                    .ThenInclude(d => d!.Specialty)
                .Where(a => a.PatientPhone == normalized)
                .ToListAsync(ct);

            var ordered = items
                .OrderByDescending(a => a.AppointmentDate)
                .ThenByDescending(a => a.StartTime)
                .ToList();

            var result = new List<AppointmentResponseDto>();
            foreach (var a in ordered)
            {
                a.BookingReference ??= "";
                a.PatientName ??= "";
                a.PatientPhone ??= normalized;
                result.Add(ToAppointmentDto(
                    a,
                    a.Clinic?.NameAr ?? "",
                    a.Clinic?.GoogleMapsUrl,
                    a.Doctor?.FullNameAr ?? "",
                    a.Doctor?.Specialty?.NameAr ?? ""
                ));
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, detail = ex.InnerException?.Message });
        }
    }

    [HttpGet("appointments/{reference}")]
    public async Task<ActionResult<AppointmentResponseDto>> GetByReference(string reference, CancellationToken ct)
    {
        var appt = await _db.Appointments
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.BookingReference == reference, ct);

        if (appt == null)
            return NotFound(new { message = "لم يتم العثور على حجز بهذا الرقم المرجعي" });

        return Ok(ToAppointmentDto(
            appt,
            appt.Clinic?.NameAr ?? "",
            appt.Clinic?.GoogleMapsUrl,
            appt.Doctor?.FullNameAr ?? "",
            appt.Doctor?.Specialty?.NameAr ?? ""
        ));
    }

    [HttpPatch("appointments/{reference}/reschedule")]
    public async Task<ActionResult<AppointmentResponseDto>> Reschedule(
        string reference,
        [FromBody] RescheduleAppointmentRequest request,
        CancellationToken ct)
    {
        var appt = await _db.Appointments
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.BookingReference == reference, ct);

        if (appt == null)
            return NotFound(new { message = "الحجز غير موجود" });

        if (appt.Status == AppointmentStatus.CancelledByPatient ||
            appt.Status == AppointmentStatus.CancelledByClinic ||
            appt.Status == AppointmentStatus.Completed)
        {
            return BadRequest(new { message = "لا يمكن إعادة جدولة موعد ملغي أو مكتمل" });
        }

        var duration = appt.EndTime - appt.StartTime;
        if (duration <= TimeSpan.Zero) duration = TimeSpan.FromMinutes(30);
        var newEnd = request.NewStartTime + duration;

        var available = await _slotEngine.IsSlotAvailableAsync(
            appt.DoctorId, request.NewDate, request.NewStartTime, newEnd, ct);

        if (!available)
            return Conflict(new { message = "الموعد الجديد غير متاح" });

        appt.AppointmentDate = request.NewDate;
        appt.StartTime = request.NewStartTime;
        appt.EndTime = newEnd;
        appt.Status = (appt.Clinic?.AutoApproveBookings ?? true)
            ? AppointmentStatus.Confirmed
            : AppointmentStatus.Pending;
        appt.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.rescheduled"), ct);

        return Ok(ToAppointmentDto(
            appt,
            appt.Clinic?.NameAr ?? "",
            appt.Clinic?.GoogleMapsUrl,
            appt.Doctor?.FullNameAr ?? "",
            appt.Doctor?.Specialty?.NameAr ?? ""
        ));
    }

    [HttpPatch("appointments/{reference}/cancel")]
    public async Task<ActionResult<AppointmentResponseDto>> Cancel(string reference, CancellationToken ct)
    {
        var appt = await _db.Appointments
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.BookingReference == reference, ct);

        if (appt == null)
            return NotFound(new { message = "الحجز غير موجود" });

        appt.Status = AppointmentStatus.CancelledByPatient;
        appt.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.cancelled"), ct);

        return Ok(ToAppointmentDto(
            appt,
            appt.Clinic?.NameAr ?? "",
            appt.Clinic?.GoogleMapsUrl,
            appt.Doctor?.FullNameAr ?? "",
            appt.Doctor?.Specialty?.NameAr ?? ""
        ));
    }

    private static string GenerateBookingReference()
    {
        var code = Random.Shared.Next(1000, 9999);
        return $"MWD-{DateTime.UtcNow:yyMMdd}-{code}";
    }

    internal static string MapStatusAr(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Pending => "بانتظار التأكيد",
        AppointmentStatus.Confirmed => "مؤكد",
        AppointmentStatus.SyncedWithClinic => "مرتبط بنظام العيادة",
        AppointmentStatus.Completed => "مكتمل",
        AppointmentStatus.CancelledByPatient => "ملغي من المريض",
        AppointmentStatus.CancelledByClinic => "ملغي من العيادة",
        AppointmentStatus.NoShow => "لم يحضر",
        AppointmentStatus.RejectedByClinic => "مرفوض من العيادة",
        AppointmentStatus.RescheduleProposed => "مقترح موعد بديل",
        _ => status.ToString()
    };

    private static AppointmentResponseDto ToAppointmentDto(
        Appointment a,
        string clinicNameAr,
        string? clinicGoogleMapsUrl,
        string doctorNameAr,
        string specialtyNameAr) => new(
        Id: a.Id,
        BookingReference: a.BookingReference,
        ClinicId: a.ClinicId,
        ClinicNameAr: clinicNameAr,
        ClinicGoogleMapsUrl: clinicGoogleMapsUrl,
        DoctorId: a.DoctorId,
        DoctorNameAr: doctorNameAr,
        SpecialtyNameAr: specialtyNameAr,
        PatientName: a.PatientName,
        PatientPhone: a.PatientPhone,
        VisitType: a.VisitType,
        VisitTypeLabelAr: a.VisitType == VisitType.FollowUp ? "مراجعة" : "كشف جديد",
        PatientNotes: a.PatientNotes,
        ClinicDecisionNote: a.ClinicDecisionNote,
        ProposedDate: a.ProposedDate,
        ProposedStartTime: a.ProposedStartTime?.ToString(@"hh\:mm"),
        AppointmentDate: a.AppointmentDate,
        StartTime: a.StartTime.ToString(@"hh\:mm"),
        EndTime: a.EndTime.ToString(@"hh\:mm"),
        Status: a.Status,
        StatusLabelAr: MapStatusAr(a.Status),
        ExternalClinicAppointmentId: a.ExternalClinicAppointmentId
    );

    private static TimeZoneInfo GetJordanTz()
    {
        foreach (var id in new[] { "Jordan Standard Time", "Asia/Amman" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch { }
        }
        return TimeZoneInfo.Utc;
    }
}
