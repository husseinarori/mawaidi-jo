using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/portal")]
[Authorize]
public class ClinicPortalController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISlotEngineService _slotEngine;
    private readonly IWebhookQueue _webhookQueue;

    public ClinicPortalController(AppDbContext db, ISlotEngineService slotEngine, IWebhookQueue webhookQueue)
    {
        _db = db;
        _slotEngine = slotEngine;
        _webhookQueue = webhookQueue;
    }

    private int? GetClinicId()
    {
        var claim = User.FindFirst("clinicId")?.Value;
        return int.TryParse(claim, out var id) ? id : null;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var targetDate = date ?? DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        if (clinic == null) return NotFound();

        var dayAppts = await _db.Appointments
            .Where(a => a.ClinicId == clinicId.Value && a.AppointmentDate == targetDate)
            .ToListAsync(ct);

        var pendingCount = dayAppts.Count(a => a.Status == AppointmentStatus.Pending);
        var confirmedCount = dayAppts.Count(a =>
            a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.SyncedWithClinic);
        var completedCount = dayAppts.Count(a => a.Status == AppointmentStatus.Completed);
        var cancelledCount = dayAppts.Count(a =>
            a.Status == AppointmentStatus.CancelledByPatient ||
            a.Status == AppointmentStatus.CancelledByClinic ||
            a.Status == AppointmentStatus.RejectedByClinic);

        return Ok(new
        {
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            clinicNameAr = clinic.NameAr,
            date = targetDate,
            autoApproveBookings = clinic.AutoApproveBookings,
            googleMapsUrl = clinic.GoogleMapsUrl,
            webhookUrl = clinic.WebhookUrl,
            pendingApprovalCount = pendingCount,
            confirmedTodayCount = confirmedCount,
            completedTodayCount = completedCount,
            cancelledTodayCount = cancelledCount,
            totalTodayCount = dayAppts.Count
        });
    }

    [HttpGet("appointments")]
    public async Task<IActionResult> GetAppointments([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var query = _db.Appointments
            .Include(a => a.Doctor)
            .Where(a => a.ClinicId == clinicId.Value);

        if (date.HasValue)
            query = query.Where(a => a.AppointmentDate == date.Value);

        var items = await query
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Select(a => new
            {
                a.Id,
                a.BookingReference,
                a.DoctorId,
                doctorNameAr = a.Doctor != null ? a.Doctor.FullNameAr : "",
                a.PatientName,
                a.PatientPhone,
                a.VisitType,
                visitTypeLabelAr = a.VisitType == VisitType.FollowUp ? "مراجعة" : "كشف جديد",
                a.PatientNotes,
                a.ClinicDecisionNote,
                a.ProposedDate,
                proposedStartTime = a.ProposedStartTime.HasValue ? a.ProposedStartTime.Value.ToString(@"hh\:mm") : null,
                a.AppointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                endTime = a.EndTime.ToString(@"hh\:mm"),
                a.Status,
                statusLabelAr = PatientBookingController.MapStatusAr(a.Status),
                a.ExternalClinicAppointmentId
            })
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost("appointments/{id:int}/approve")]
    public async Task<IActionResult> ApproveAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        appt.Status = AppointmentStatus.Confirmed;
        appt.ClinicDecisionNote = "تم تأكيد الموعد من قبل العيادة";
        appt.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.confirmed"), ct);
        return Ok(new { message = "تم قبول وتأكيد الموعد بنجاح", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/reject")]
    public async Task<IActionResult> RejectAppointment(int id, [FromBody] RejectAppointmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        appt.Status = AppointmentStatus.RejectedByClinic;
        appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(req.ReasonAr)
            ? "تم رفض الموعد من قبل العيادة"
            : req.ReasonAr.Trim();
        appt.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.rejected"), ct);
        return Ok(new { message = "تم رفض الموعد", appt.BookingReference, appt.Status, appt.ClinicDecisionNote });
    }

    [HttpPost("appointments/{id:int}/propose-reschedule")]
    public async Task<IActionResult> ProposeReschedule(int id, [FromBody] ProposeRescheduleRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        appt.Status = AppointmentStatus.RescheduleProposed;
        appt.ProposedDate = req.ProposedDate;
        appt.ProposedStartTime = req.ProposedStartTime;
        appt.ClinicDecisionNote = req.NoteAr?.Trim() ?? "اقترحت العيادة موعداً بديلاً";
        appt.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.reschedule_proposed"), ct);
        return Ok(new
        {
            message = "تم إرسال اقتراح الموعد البديل",
            appt.BookingReference,
            appt.ProposedDate,
            proposedStartTime = req.ProposedStartTime.ToString(@"hh\:mm")
        });
    }

    [HttpPost("appointments/manual")]
    public async Task<IActionResult> CreateManualAppointment([FromBody] ManualAppointmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var doctor = await _db.Doctors
            .FirstOrDefaultAsync(d => d.Id == req.DoctorId && d.ClinicId == clinicId.Value && d.IsActive, ct);
        if (doctor == null) return NotFound(new { message = "الطبيب غير تابع لهذه العيادة" });

        var duration = TimeSpan.FromMinutes(Math.Max(10, doctor.SlotDurationMinutes));
        var endTime = req.StartTime + duration;

        var available = await _slotEngine.IsSlotAvailableAsync(doctor.Id, req.AppointmentDate, req.StartTime, endTime, ct);
        if (!available)
            return Conflict(new { message = "هذا الوقت غير متاح أو متعارض مع موعد آخر" });

        var appt = new Appointment
        {
            BookingReference = $"MWD-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(1000, 9999)}",
            ClinicId = clinicId.Value,
            DoctorId = doctor.Id,
            PatientName = req.PatientName.Trim(),
            PatientPhone = req.PatientPhone.Trim(),
            VisitType = req.VisitType == 0 ? VisitType.NewVisit : req.VisitType,
            PatientNotes = req.PatientNotes?.Trim(),
            AppointmentDate = req.AppointmentDate,
            StartTime = req.StartTime,
            EndTime = endTime,
            Status = AppointmentStatus.Confirmed
        };

        _db.Appointments.Add(appt);
        await _db.SaveChangesAsync(ct);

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

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateClinicSettingsRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        if (clinic == null) return NotFound();

        clinic.AutoApproveBookings = req.AutoApproveBookings;
        clinic.GoogleMapsUrl = string.IsNullOrWhiteSpace(req.GoogleMapsUrl) ? null : req.GoogleMapsUrl.Trim();
        clinic.WebhookUrl = string.IsNullOrWhiteSpace(req.WebhookUrl) ? null : req.WebhookUrl.Trim();

        await _db.SaveChangesAsync(ct);
        return Ok(new
        {
            message = "تم تحديث إعدادات العيادة بنجاح",
            clinic.AutoApproveBookings,
            clinic.GoogleMapsUrl,
            clinic.WebhookUrl
        });
    }
}
