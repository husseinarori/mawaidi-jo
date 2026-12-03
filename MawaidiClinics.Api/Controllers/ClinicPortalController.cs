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
    private readonly IBookingLifecycleService _lifecycle;
    private readonly IPatientNotificationService _notifications;

    public ClinicPortalController(AppDbContext db, ISlotEngineService slotEngine, IWebhookQueue webhookQueue, IBookingLifecycleService lifecycle, IPatientNotificationService notifications)
    {
        _db = db;
        _slotEngine = slotEngine;
        _webhookQueue = webhookQueue;
        _lifecycle = lifecycle;
        _notifications = notifications;
    }

    private int? GetClinicId()
    {
        var claim = User.FindFirst("clinicId")?.Value;
        return int.TryParse(claim, out var id) ? id : null;
    }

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

    private async Task<bool> ExceedsHourlyCapacityAsync(
        Clinic? clinic,
        int clinicId,
        DateOnly date,
        TimeSpan startTime,
        int? excludeAppointmentId,
        CancellationToken ct)
    {
        if (clinic == null || clinic.MaxPatientsPerHour <= 0)
            return false;

        var hourStart = new TimeSpan(startTime.Hours, 0, 0);
        var hourEnd = hourStart.Add(TimeSpan.FromHours(1));
        var query = _db.Appointments
            .Where(a => a.ClinicId == clinicId && a.AppointmentDate == date);

        if (excludeAppointmentId.HasValue)
            query = query.Where(a => a.Id != excludeAppointmentId.Value);

        var sameDayAppts = await query
            .Select(a => new { a.StartTime, a.Status })
            .ToListAsync(ct);

        var countInHour = sameDayAppts.Count(a =>
            a.StartTime >= hourStart &&
            a.StartTime < hourEnd &&
            a.Status != AppointmentStatus.CancelledByPatient &&
            a.Status != AppointmentStatus.CancelledByClinic &&
            a.Status != AppointmentStatus.RejectedByClinic);

        return countInHour >= clinic.MaxPatientsPerHour;
    }

    private static string ResolveIntegrationStatus(Appointment appt, string? webhookUrl)
    {
        if (appt.Status == AppointmentStatus.SyncedWithClinic || !string.IsNullOrWhiteSpace(appt.ExternalClinicAppointmentId))
            return "Synced";
        return string.IsNullOrWhiteSpace(webhookUrl) ? "NotRequired" : "PendingSync";
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var jordanToday = GetJordanToday();
        var targetDate = date ?? jordanToday;
        var clinic = await _db.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        if (clinic == null) return NotFound();

        var allClinicAppts = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.ClinicId == clinicId.Value)
            .ToListAsync(ct);

        var scopedAppts = date.HasValue
            ? allClinicAppts.Where(a => a.AppointmentDate == date.Value).ToList()
            : allClinicAppts;

        static bool IsCancelledOrRejected(AppointmentStatus st) =>
            st == AppointmentStatus.CancelledByPatient ||
            st == AppointmentStatus.CancelledByClinic ||
            st == AppointmentStatus.RejectedByClinic;

        static bool IsConfirmedLike(AppointmentStatus st) =>
            st == AppointmentStatus.Confirmed || st == AppointmentStatus.SyncedWithClinic;

        var pendingCount = scopedAppts.Count(a => a.Status == AppointmentStatus.Pending);
        var confirmedCount = scopedAppts.Count(a => IsConfirmedLike(a.Status));
        var completedCount = scopedAppts.Count(a => a.Status == AppointmentStatus.Completed);
        var cancelledCount = scopedAppts.Count(a => IsCancelledOrRejected(a.Status));

        var todayList = allClinicAppts.Where(a => a.AppointmentDate == jordanToday).ToList();

        var trendStart = jordanToday.AddDays(-7);
        var trendDays = Enumerable.Range(0, 14)
            .Select(offset =>
            {
                var d = trendStart.AddDays(offset);
                var dayItems = allClinicAppts.Where(a => a.AppointmentDate == d).ToList();
                return new
                {
                    date = d,
                    total = dayItems.Count,
                    confirmed = dayItems.Count(a => IsConfirmedLike(a.Status)),
                    completed = dayItems.Count(a => a.Status == AppointmentStatus.Completed),
                    cancelled = dayItems.Count(a => IsCancelledOrRejected(a.Status))
                };
            })
            .ToList();

        var doctors = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Specialty)
            .Where(d => d.ClinicId == clinicId.Value && d.IsActive)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

        var doctorsOverview = doctors.Select(d =>
        {
            var docAppts = allClinicAppts.Where(a => a.DoctorId == d.Id).ToList();
            return new
            {
                id = d.Id,
                fullNameAr = d.FullNameAr,
                titleAr = d.TitleAr,
                specialtyNameAr = d.Specialty?.NameAr ?? "",
                consultationFeeJod = d.ConsultationFeeJod,
                slotDurationMinutes = d.SlotDurationMinutes,
                todayCount = docAppts.Count(a => a.AppointmentDate == jordanToday && !IsCancelledOrRejected(a.Status)),
                totalCount = docAppts.Count
            };
        }).ToList();

        var recentActivity = await _db.AppointmentStatusHistories
            .AsNoTracking()
            .Include(h => h.Appointment)
            .Where(h => h.Appointment != null && h.Appointment.ClinicId == clinicId.Value)
            .OrderByDescending(h => h.ChangedAt)
            .Take(8)
            .Select(h => new
            {
                h.Id,
                h.AppointmentId,
                bookingReference = h.Appointment != null ? h.Appointment.BookingReference : "",
                patientName = h.Appointment != null ? h.Appointment.PatientName : "",
                previousStatus = h.PreviousStatus,
                newStatus = h.NewStatus,
                h.ChangedBy,
                h.ChangedAt,
                h.Reason,
                h.Notes
            })
            .ToListAsync(ct);

        var recentAppointments = allClinicAppts
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(6)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference,
                patientName = a.PatientName,
                doctorNameAr = a.Doctor?.FullNameAr ?? "",
                appointmentDate = a.AppointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                status = a.Status,
                statusLabelAr = PatientBookingController.MapStatusAr(a.Status)
            })
            .ToList();

        var upcomingAppointments = allClinicAppts
            .Where(a => a.AppointmentDate >= jordanToday && !IsCancelledOrRejected(a.Status) && a.Status != AppointmentStatus.Completed)
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Take(6)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference,
                patientName = a.PatientName,
                patientPhone = a.PatientPhone,
                doctorNameAr = a.Doctor?.FullNameAr ?? "",
                specialtyNameAr = a.Doctor?.Specialty?.NameAr ?? "",
                appointmentDate = a.AppointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                status = a.Status,
                statusLabelAr = PatientBookingController.MapStatusAr(a.Status)
            })
            .ToList();

        return Ok(new
        {
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            clinicNameAr = clinic.NameAr,
            date = targetDate,
            todayDate = jordanToday,
            autoApproveBookings = clinic.AutoApproveBookings,
            maxPatientsPerHour = clinic.MaxPatientsPerHour,
            googleMapsUrl = clinic.GoogleMapsUrl,
            webhookUrl = clinic.WebhookUrl,
            pendingApprovalCount = pendingCount,
            confirmedTodayCount = confirmedCount,
            completedTodayCount = completedCount,
            cancelledTodayCount = cancelledCount,
            totalTodayCount = scopedAppts.Count,
            allTimeTotalCount = allClinicAppts.Count,
            todayAppointmentsCount = todayList.Count,
            todayPendingCount = todayList.Count(a => a.Status == AppointmentStatus.Pending),
            todayConfirmedCount = todayList.Count(a => IsConfirmedLike(a.Status)),
            todayCompletedCount = todayList.Count(a => a.Status == AppointmentStatus.Completed),
            todayCancelledCount = todayList.Count(a => IsCancelledOrRejected(a.Status)),
            trendDays,
            doctorsOverview,
            recentActivity,
            recentAppointments,
            upcomingAppointments
        });
    }

    [HttpGet("doctors")]
    public async Task<IActionResult> GetPortalDoctors(CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var docs = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .Where(d => d.ClinicId == clinicId.Value && d.IsActive)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

        var result = docs.Select(d => new
        {
            d.Id,
            d.FullNameAr,
            d.TitleAr,
            specialtyNameAr = d.Specialty?.NameAr ?? "",
            d.ConsultationFeeJod,
            d.SlotDurationMinutes,
            schedules = d.Schedules
                .OrderBy(s => s.DayOfWeek)
                .Select(s => new
                {
                    s.DayOfWeek,
                    startTime = s.StartTime.ToString(@"hh\:mm"),
                    endTime = s.EndTime.ToString(@"hh\:mm"),
                    s.IsWorkingDay
                })
        });

        return Ok(result);
    }

    [HttpGet("appointments")]
    public async Task<IActionResult> GetAppointments([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);

        var query = _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.ClinicId == clinicId.Value);

        if (date.HasValue)
            query = query.Where(a => a.AppointmentDate == date.Value);

        var rawList = await query.ToListAsync(ct);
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
                statusLabelAr = PatientBookingController.MapStatusAr(a.Status),
                a.ExternalClinicAppointmentId,
                bookingSource = manualIds.Contains(a.Id) ? "ManualClinic" : "OnlinePortal",
                isCheckedIn = checkedInIds.Contains(a.Id),
                integrationStatus = ResolveIntegrationStatus(a, clinic?.WebhookUrl),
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

        var clinic = await _db.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);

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
                previousStatusLabelAr = PatientBookingController.MapStatusAr(h.PreviousStatus),
                h.NewStatus,
                newStatusLabelAr = PatientBookingController.MapStatusAr(h.NewStatus),
                h.ChangedBy,
                h.ChangedAt,
                h.Reason,
                h.Notes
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

        var isManual = histories.Any(h => h.Reason == "ManualClinicBooking");
        var isCheckedIn = histories.Any(h => h.Reason == "PatientCheckedIn");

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
            statusLabelAr = PatientBookingController.MapStatusAr(appt.Status),
            appt.ExternalClinicAppointmentId,
            bookingSource = isManual ? "ManualClinic" : "OnlinePortal",
            isCheckedIn,
            integrationStatus = ResolveIntegrationStatus(appt, clinic?.WebhookUrl),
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

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن تأكيد الموعد في حالته الحالية" });

        appt.ClinicDecisionNote = "تم تأكيد الموعد من قبل العيادة";
        _lifecycle.RecordTransition(appt, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin, $"Clinic:{clinicId.Value}", "ClinicApproved", appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "BookingAccepted",
            "تم قبول وتأكيد موعدك", "Appointment Confirmed",
            $"وافقت العيادة على موعدك رقم {appt.BookingReference} بتاريخ {appt.AppointmentDate:yyyy-MM-dd} الساعة {appt.StartTime:hh\\:mm}",
            $"Clinic approved your booking {appt.BookingReference} for {appt.AppointmentDate:yyyy-MM-dd} at {appt.StartTime:hh\\:mm}");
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

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.RejectedByClinic, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن رفض الموعد في حالته الحالية" });

        appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(req.ReasonAr)
            ? "تم رفض الموعد من قبل العيادة"
            : req.ReasonAr.Trim();
        _lifecycle.RecordTransition(appt, AppointmentStatus.RejectedByClinic, StatusActorRole.ClinicAdmin, $"Clinic:{clinicId.Value}", "ClinicRejected", appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "BookingRejected",
            "تم رفض طلب الموعد", "Booking Request Declined",
            $"تم رفض الموعد {appt.BookingReference}: {appt.ClinicDecisionNote}",
            $"Booking {appt.BookingReference} was declined.");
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

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.RescheduleProposed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن اقتراح موعد بديل لهذا الحجز" });

        appt.ProposedDate = req.ProposedDate;
        appt.ProposedStartTime = req.ProposedStartTime;
        appt.ClinicDecisionNote = req.NoteAr?.Trim() ?? "اقترحت العيادة موعداً بديلاً";
        _lifecycle.RecordTransition(appt, AppointmentStatus.RescheduleProposed, StatusActorRole.ClinicAdmin, $"Clinic:{clinicId.Value}", "ClinicProposedReschedule", appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "AlternativeAppointment",
            "اقترحت العيادة موعداً بديلاً", "Alternative Slot Proposed",
            $"تقترح العيادة الموعد البديل {req.ProposedDate:yyyy-MM-dd} الساعة {req.ProposedStartTime:hh\\:mm} للحجز {appt.BookingReference}",
            $"Clinic proposed an alternative slot on {req.ProposedDate:yyyy-MM-dd} at {req.ProposedStartTime:hh\\:mm} for {appt.BookingReference}");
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

    [HttpPost("appointments/{id:int}/reschedule")]
    public async Task<IActionResult> RescheduleAppointment(int id, [FromBody] PortalRescheduleRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .Include(a => a.Doctor)
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن تعديل وقت هذا الموعد في حالته الحالية" });

        var duration = appt.EndTime - appt.StartTime;
        if (duration <= TimeSpan.Zero)
            duration = TimeSpan.FromMinutes(Math.Max(10, appt.Doctor?.SlotDurationMinutes ?? 30));
        var newEnd = req.NewStartTime + duration;

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var available = await _slotEngine.IsSlotAvailableAsync(appt.DoctorId, req.NewDate, req.NewStartTime, newEnd, ct, appt.Id);
        if (!available)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "الموعد الجديد غير متاح أو متعارض مع موعد آخر" });
        }

        if (await ExceedsHourlyCapacityAsync(clinic, clinicId.Value, req.NewDate, req.NewStartTime, appt.Id, ct))
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة للعيادة" });
        }

        appt.AppointmentDate = req.NewDate;
        appt.StartTime = req.NewStartTime;
        appt.EndTime = newEnd;
        appt.ProposedDate = null;
        appt.ProposedStartTime = null;
        appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(req.NoteAr)
            ? $"تم تعديل الموعد إلى {req.NewDate:yyyy-MM-dd} {req.NewStartTime:hh\\:mm}"
            : req.NoteAr.Trim();

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.Confirmed,
            StatusActorRole.ClinicAdmin,
            $"Clinic:{clinicId.Value}",
            "ClinicReschedule",
            appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "AppointmentRescheduled",
            "تم تعديل موعدك من العيادة", "Appointment Rescheduled by Clinic",
            $"تم تعديل موعد {appt.BookingReference} إلى {req.NewDate:yyyy-MM-dd} الساعة {req.NewStartTime:hh\\:mm}",
            $"Booking {appt.BookingReference} was rescheduled to {req.NewDate:yyyy-MM-dd} at {req.NewStartTime:hh\\:mm}");

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.rescheduled"), ct);
        return Ok(new { message = "تم تعديل موعد الحجز بنجاح", appt.BookingReference, appt.AppointmentDate });
    }

    [HttpPost("appointments/{id:int}/check-in")]
    public async Task<IActionResult> CheckInAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (appt.Status != AppointmentStatus.Confirmed && appt.Status != AppointmentStatus.SyncedWithClinic)
            return BadRequest(new { message = "يمكن تسجيل الوصول للمواعيد المؤكدة فقط" });

        _lifecycle.RecordTransition(
            appt,
            appt.Status,
            StatusActorRole.ClinicAdmin,
            $"Clinic:{clinicId.Value}",
            "PatientCheckedIn",
            "تم تسجيل وصول المريض في العيادة");

        await _db.SaveChangesAsync(ct);
        return Ok(new { message = "تم تسجيل وصول المريض بنجاح", appt.BookingReference });
    }

    [HttpPost("appointments/{id:int}/complete")]
    public async Task<IActionResult> CompleteAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.Completed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن إكمال الموعد في حالته الحالية" });

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.Completed,
            StatusActorRole.ClinicAdmin,
            $"Clinic:{clinicId.Value}",
            "ClinicCompleted",
            "تم إتمام الزيارة الطبية");

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.completed"), ct);
        return Ok(new { message = "تم تسجيل اكتمال الموعد بنجاح", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/cancel")]
    public async Task<IActionResult> CancelAppointment(int id, [FromBody] CancelClinicAppointmentRequest? req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.CancelledByClinic, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن إلغاء الموعد في حالته الحالية" });

        appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(req?.ReasonAr)
            ? "تم إلغاء الموعد من قبل العيادة"
            : req!.ReasonAr!.Trim();

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.CancelledByClinic,
            StatusActorRole.ClinicAdmin,
            $"Clinic:{clinicId.Value}",
            "CancelledByClinic",
            appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "BookingCancelled",
            "تم إلغاء الموعد من العيادة", "Appointment Cancelled by Clinic",
            $"تم إلغاء الحجز {appt.BookingReference}: {appt.ClinicDecisionNote}",
            $"Booking {appt.BookingReference} was cancelled by the clinic.");

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.cancelled"), ct);
        return Ok(new { message = "تم إلغاء الموعد من قبل العيادة", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/no-show")]
    public async Task<IActionResult> MarkNoShowAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.NoShow, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن تسجيل عدم الحضور لهذا الموعد في حالته الحالية" });

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.NoShow,
            StatusActorRole.ClinicAdmin,
            $"Clinic:{clinicId.Value}",
            "PatientNoShow",
            "لم يحضر المريض في الموعد المحدد");

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.no_show"), ct);
        return Ok(new { message = "تم تسجيل الموعد كـ لم يحضر", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/manual")]
    public async Task<IActionResult> CreateManualAppointment([FromBody] ManualAppointmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var doctor = await _db.Doctors
            .FirstOrDefaultAsync(d => d.Id == req.DoctorId && d.ClinicId == clinicId.Value && d.IsActive, ct);
        if (doctor == null) return NotFound(new { message = "الطبيب غير تابع لهذه العيادة" });

        var normalizedPhone = req.PatientPhone.Trim();
        var isBlocked = await _db.BlockedPatients.AnyAsync(b => b.PatientPhone == normalizedPhone, ct);
        if (isBlocked)
            return BadRequest(new { message = "رقم الهاتف محظور من تسجيل حجوزات" });

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        var duration = TimeSpan.FromMinutes(Math.Max(10, doctor.SlotDurationMinutes));
        var endTime = req.StartTime + duration;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var available = await _slotEngine.IsSlotAvailableAsync(doctor.Id, req.AppointmentDate, req.StartTime, endTime, ct);
        if (!available)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "هذا الوقت غير متاح أو متعارض مع موعد آخر" });
        }

        if (await ExceedsHourlyCapacityAsync(clinic, clinicId.Value, req.AppointmentDate, req.StartTime, null, ct))
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة للعيادة" });
        }

        var appt = new Appointment
        {
            BookingReference = $"MWD-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(1000, 9999)}",
            ClinicId = clinicId.Value,
            DoctorId = doctor.Id,
            PatientName = req.PatientName.Trim(),
            PatientPhone = normalizedPhone,
            VisitType = req.VisitType == 0 ? VisitType.NewVisit : req.VisitType,
            PatientNotes = req.PatientNotes?.Trim(),
            AppointmentDate = req.AppointmentDate,
            StartTime = req.StartTime,
            EndTime = endTime,
            Status = AppointmentStatus.Confirmed
        };

        _db.Appointments.Add(appt);
        _lifecycle.RecordTransition(appt, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin, $"Clinic:{clinicId.Value}", "ManualClinicBooking", req.PatientNotes);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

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
