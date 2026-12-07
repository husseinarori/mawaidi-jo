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
    private readonly IBookingLifecycleService _lifecycle;
    private readonly IPatientNotificationService _notifications;

    public PatientBookingController(
        AppDbContext db,
        ISlotEngineService slotEngine,
        IWebhookQueue webhookQueue,
        IBookingLifecycleService lifecycle,
        IPatientNotificationService notifications)
    {
        _db = db;
        _slotEngine = slotEngine;
        _webhookQueue = webhookQueue;
        _lifecycle = lifecycle;
        _notifications = notifications;
    }

    [HttpGet("locations")]
    public async Task<ActionResult<List<CityAreaDto>>> GetLocations(CancellationToken ct)
    {
        var items = await _db.CityAreas
            .AsNoTracking()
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
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(s => new SpecialtyDto(s.Id, s.NameAr, s.NameEn, s.IconName))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpGet("clinics")]
    public async Task<ActionResult<List<ClinicSummaryDto>>> GetClinics(
        [FromQuery] string? governorate,
        [FromQuery] int? cityAreaId,
        [FromQuery] int? specialtyId,
        [FromQuery] string? search,
        [FromQuery] bool? openNow,
        [FromQuery] string? sort,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken ct = default)
    {
        var query = _db.Clinics
            .AsNoTracking()
            .AsSplitQuery()
            .Include(c => c.CityArea)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Schedules)
            .Where(c => c.IsActive);

        if (!string.IsNullOrWhiteSpace(governorate))
        {
            var gov = governorate.Trim();
            query = query.Where(c => c.CityArea != null && c.CityArea.GovernorateAr.Contains(gov));
        }

        if (cityAreaId.HasValue && cityAreaId.Value > 0)
        {
            query = query.Where(c => c.CityAreaId == cityAreaId.Value);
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

        var result = clinics.Select(ToClinicSummaryDto).ToList();

        if (openNow == true)
            result = result.Where(r => r.IsOpenNow).ToList();

        result = (sort ?? "").Trim().ToLowerInvariant() switch
        {
            "name" => result.OrderBy(r => r.NameAr).ToList(),
            "doctors" => result.OrderByDescending(r => r.DoctorsCount).ThenByDescending(r => r.Rating).ToList(),
            _ => result.OrderByDescending(r => r.Rating).ToList()
        };

        if (page.HasValue || pageSize.HasValue)
        {
            var safePage = Math.Max(1, page ?? 1);
            var safeSize = Math.Clamp(pageSize ?? 20, 1, 100);
            result = result.Skip((safePage - 1) * safeSize).Take(safeSize).ToList();
        }

        return Ok(result);
    }

    internal static ClinicSummaryDto ToClinicSummaryDto(Clinic c)
    {
        var jordanNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, GetJordanTz());
        var todayDow = jordanNow.DayOfWeek;
        var nowTime = jordanNow.TimeOfDay;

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
    }

    [HttpGet("clinics/{clinicId:int}")]
    public async Task<IActionResult> GetClinicDetails(int clinicId, CancellationToken ct)
    {
        var clinic = await _db.Clinics
            .AsNoTracking()
            .Include(c => c.CityArea)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Specialty)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Schedules)
            .FirstOrDefaultAsync(c => c.Id == clinicId && c.IsActive, ct);

        if (clinic == null)
            return NotFound(new { message = "العيادة غير موجودة" });

        var summary = ToClinicSummaryDto(clinic);
        var doctors = clinic.Doctors.Select(d => new
        {
            d.Id,
            d.ClinicId,
            clinicNameAr = clinic.NameAr,
            d.SpecialtyId,
            specialtyNameAr = d.Specialty?.NameAr ?? "",
            specialtyNameEn = d.Specialty?.NameEn ?? "",
            d.FullNameAr,
            d.TitleAr,
            d.ConsultationFeeJod,
            d.SlotDurationMinutes,
            d.BioAr,
            d.ExperienceYears,
            d.PhotoUrl,
            schedules = d.Schedules
                .OrderBy(s => s.DayOfWeek)
                .Select(s => new DoctorScheduleDto(
                    (int)s.DayOfWeek,
                    s.StartTime.ToString(@"hh\:mm"),
                    s.EndTime.ToString(@"hh\:mm"),
                    s.BreakStart?.ToString(@"hh\:mm"),
                    s.BreakEnd?.ToString(@"hh\:mm"),
                    s.IsWorkingDay
                ))
        }).ToList();

        var specialties = clinic.Doctors
            .Where(d => d.Specialty != null)
            .Select(d => d.Specialty!)
            .GroupBy(s => s.Id)
            .Select(g => g.First())
            .Select(s => new SpecialtyDto(s.Id, s.NameAr, s.NameEn, s.IconName))
            .ToList();

        var reviewsCount = await _db.ClinicReviews.CountAsync(r => r.ClinicId == clinicId, ct);
        var treatments = await _db.ClinicTreatments
            .AsNoTracking()
            .Where(t => t.ClinicId == clinicId && t.IsAvailable)
            .OrderBy(t => t.CategoryAr ?? "")
            .ThenBy(t => t.Id)
            .Select(t => new ClinicTreatmentDto(
                t.Id,
                t.ClinicId,
                t.NameAr,
                t.NameEn,
                t.CategoryAr,
                t.CategoryEn,
                t.DescriptionAr,
                t.DescriptionEn,
                t.PriceJod,
                t.DurationMinutes,
                t.IsAvailable))
            .ToListAsync(ct);

        return Ok(new
        {
            summary.Id,
            summary.ClinicCode,
            summary.NameAr,
            summary.NameEn,
            summary.BioAr,
            summary.GovernorateAr,
            summary.AreaAr,
            summary.AddressAr,
            summary.GoogleMapsUrl,
            summary.Phone,
            summary.Rating,
            reviewsCount,
            summary.IsOpenNow,
            summary.AutoApproveBookings,
            summary.DoctorsCount,
            clinic.MaxPatientsPerHour,
            specialties,
            doctors,
            treatments
        });
    }

    [HttpGet("doctors/{doctorId:int}")]
    public async Task<IActionResult> GetDoctorDetails(int doctorId, CancellationToken ct)
    {
        var doctor = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Clinic)
                .ThenInclude(c => c!.CityArea)
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .FirstOrDefaultAsync(d => d.Id == doctorId && d.IsActive && d.Clinic != null && d.Clinic.IsActive, ct);

        if (doctor == null || doctor.Clinic == null)
            return NotFound(new { message = "الطبيب غير موجود" });

        var doctorReviewsCount = await _db.ClinicReviews.CountAsync(r => r.DoctorId == doctorId, ct);
        var doctorAverageRating = doctorReviewsCount > 0
            ? Math.Round(await _db.ClinicReviews.Where(r => r.DoctorId == doctorId).AverageAsync(r => (double)r.Rating, ct), 1)
            : (double?)null;

        return Ok(new
        {
            doctor.Id,
            doctor.ClinicId,
            clinicNameAr = doctor.Clinic.NameAr,
            clinicNameEn = doctor.Clinic.NameEn,
            clinicAddressAr = doctor.Clinic.AddressAr,
            clinicPhone = doctor.Clinic.Phone,
            clinicGoogleMapsUrl = doctor.Clinic.GoogleMapsUrl,
            governorateAr = doctor.Clinic.CityArea?.GovernorateAr ?? "",
            areaAr = doctor.Clinic.CityArea?.AreaAr ?? "",
            doctor.SpecialtyId,
            specialtyNameAr = doctor.Specialty?.NameAr ?? "",
            specialtyNameEn = doctor.Specialty?.NameEn ?? "",
            doctor.FullNameAr,
            doctor.TitleAr,
            doctor.ConsultationFeeJod,
            doctor.SlotDurationMinutes,
            doctor.BioAr,
            doctor.ExperienceYears,
            doctor.PhotoUrl,
            reviewsCount = doctorReviewsCount,
            averageRating = doctorAverageRating,
            schedules = doctor.Schedules
                .OrderBy(s => s.DayOfWeek)
                .Select(s => new DoctorScheduleDto(
                    (int)s.DayOfWeek,
                    s.StartTime.ToString(@"hh\:mm"),
                    s.EndTime.ToString(@"hh\:mm"),
                    s.BreakStart?.ToString(@"hh\:mm"),
                    s.BreakEnd?.ToString(@"hh\:mm"),
                    s.IsWorkingDay
                ))
        });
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

        var normalizedPhone = request.PatientPhone.Trim();
        var isBlocked = await _db.BlockedPatients.AnyAsync(b => b.PatientPhone == normalizedPhone, ct);
        if (isBlocked)
            return BadRequest(new { message = "رقم الهاتف محظور من إنشاء حجوزات جديدة" });

        var slotDuration = TimeSpan.FromMinutes(Math.Max(10, doctor.SlotDurationMinutes));
        var endTime = request.StartTime + slotDuration;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var isAvailable = await _slotEngine.IsSlotAvailableAsync(
            doctor.Id, request.AppointmentDate, request.StartTime, endTime, ct);

        if (!isAvailable)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "عذراً، الموعد المختار غير متاح أو تم حجزه للتو." });
        }

        var duplicateSameSlot = await _db.Appointments.AnyAsync(a =>
            a.DoctorId == doctor.Id &&
            a.AppointmentDate == request.AppointmentDate &&
            a.StartTime == request.StartTime &&
            a.PatientPhone == normalizedPhone &&
            a.Status != AppointmentStatus.CancelledByPatient &&
            a.Status != AppointmentStatus.CancelledByClinic &&
            a.Status != AppointmentStatus.RejectedByClinic, ct);

        if (duplicateSameSlot)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "يوجد لديك حجز فعال مسبقاً في هذا الموعد" });
        }

        if (doctor.Clinic.MaxPatientsPerHour > 0)
        {
            var hourStart = new TimeSpan(request.StartTime.Hours, 0, 0);
            var hourEnd = hourStart.Add(TimeSpan.FromHours(1));
            var sameDayAppts = await _db.Appointments
                .Where(a => a.ClinicId == doctor.ClinicId && a.AppointmentDate == request.AppointmentDate)
                .Select(a => new { a.StartTime, a.Status })
                .ToListAsync(ct);

            var countInHour = sameDayAppts.Count(a =>
                a.StartTime >= hourStart &&
                a.StartTime < hourEnd &&
                a.Status != AppointmentStatus.CancelledByPatient &&
                a.Status != AppointmentStatus.CancelledByClinic &&
                a.Status != AppointmentStatus.RejectedByClinic);

            if (countInHour >= doctor.Clinic.MaxPatientsPerHour)
            {
                await tx.RollbackAsync(ct);
                return Conflict(new { message = "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة لهذه العيادة" });
            }
        }

        var initialStatus = doctor.Clinic.AutoApproveBookings
            ? AppointmentStatus.Confirmed
            : AppointmentStatus.Pending;

        var appointment = new Appointment
        {
            BookingReference = GenerateBookingReference(),
            ClinicId = doctor.ClinicId,
            DoctorId = doctor.Id,
            PatientName = request.PatientName.Trim(),
            PatientPhone = normalizedPhone,
            VisitType = request.VisitType == 0 ? VisitType.NewVisit : request.VisitType,
            PatientNotes = string.IsNullOrWhiteSpace(request.PatientNotes) ? null : request.PatientNotes.Trim(),
            AppointmentDate = request.AppointmentDate,
            StartTime = request.StartTime,
            EndTime = endTime,
            Status = initialStatus
        };

        _db.Appointments.Add(appointment);
        _lifecycle.RecordTransition(
            appointment,
            initialStatus,
            StatusActorRole.Patient,
            $"Patient:{normalizedPhone}",
            "PatientBooked",
            appointment.PatientNotes);
        _notifications.QueueNotification(
            normalizedPhone,
            appointment.Id,
            appointment.BookingReference,
            initialStatus == AppointmentStatus.Confirmed ? "BookingConfirmed" : "BookingCreated",
            initialStatus == AppointmentStatus.Confirmed ? "تم تأكيد حجزك" : "تم استلام طلب الحجز",
            initialStatus == AppointmentStatus.Confirmed ? "Booking Confirmed" : "Booking Request Received",
            $"موعدك لدى {doctor.Clinic.NameAr} مع {doctor.FullNameAr} بتاريخ {appointment.AppointmentDate:yyyy-MM-dd} الساعة {appointment.StartTime:hh\\:mm}",
            $"Your booking at {doctor.Clinic.NameEn} on {appointment.AppointmentDate:yyyy-MM-dd} at {appointment.StartTime:hh\\:mm}");
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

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
            .AsNoTracking()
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

    [HttpGet("appointments/{reference}/details")]
    public async Task<IActionResult> GetAppointmentDetails(string reference, CancellationToken ct)
    {
        var appt = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.BookingReference == reference, ct);

        if (appt == null)
            return NotFound(new { message = "لم يتم العثور على حجز بهذا الرقم المرجعي" });

        var histories = await _db.AppointmentStatusHistories
            .AsNoTracking()
            .Where(h => h.AppointmentId == appt.Id)
            .OrderByDescending(h => h.ChangedAt)
            .ThenByDescending(h => h.Id)
            .Select(h => new
            {
                h.Id,
                h.PreviousStatus,
                previousStatusLabelAr = MapStatusAr(h.PreviousStatus),
                h.NewStatus,
                newStatusLabelAr = MapStatusAr(h.NewStatus),
                h.ChangedBy,
                h.ChangedAt,
                h.Reason,
                h.Notes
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
            statusLabelAr = MapStatusAr(appt.Status),
            appt.ExternalClinicAppointmentId,
            statusHistory = histories
        });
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
            appt.Status == AppointmentStatus.Completed ||
            appt.Status == AppointmentStatus.RejectedByClinic)
        {
            return BadRequest(new { message = "لا يمكن إعادة جدولة موعد ملغي أو مرفوض أو مكتمل" });
        }

        var duration = appt.EndTime - appt.StartTime;
        if (duration <= TimeSpan.Zero) duration = TimeSpan.FromMinutes(Math.Max(10, appt.Doctor?.SlotDurationMinutes ?? 30));
        var newEnd = request.NewStartTime + duration;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var available = await _slotEngine.IsSlotAvailableAsync(
            appt.DoctorId, request.NewDate, request.NewStartTime, newEnd, ct, appt.Id);

        if (!available)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "الموعد الجديد غير متاح" });
        }

        var wasProposedByClinic = appt.Status == AppointmentStatus.RescheduleProposed;
        appt.AppointmentDate = request.NewDate;
        appt.StartTime = request.NewStartTime;
        appt.EndTime = newEnd;
        appt.ProposedDate = null;
        appt.ProposedStartTime = null;
        appt.ClinicDecisionNote = null;
        var targetStatus = wasProposedByClinic
            ? AppointmentStatus.Confirmed
            : ((appt.Clinic?.AutoApproveBookings ?? true)
                ? AppointmentStatus.Confirmed
                : AppointmentStatus.Pending);
        if (!_lifecycle.CanTransition(appt.Status, targetStatus, StatusActorRole.Patient))
        {
            await tx.RollbackAsync(ct);
            return BadRequest(new { message = "انتقال حالة الحجز غير مسموح" });
        }
        _lifecycle.RecordTransition(
            appt,
            targetStatus,
            StatusActorRole.Patient,
            $"Patient:{appt.PatientPhone}",
            wasProposedByClinic ? "AcceptClinicProposedSlot" : "PatientReschedule",
            $"New slot: {request.NewDate:yyyy-MM-dd} {request.NewStartTime:hh\\:mm}"
        );
        _notifications.QueueNotification(
            appt.PatientPhone,
            appt.Id,
            appt.BookingReference,
            "AppointmentRescheduled",
            "تم تعديل موعد الحجز",
            "Appointment Rescheduled",
            $"تم تحديث موعدك إلى {request.NewDate:yyyy-MM-dd} الساعة {request.NewStartTime:hh\\:mm}",
            $"Your appointment has been updated to {request.NewDate:yyyy-MM-dd} at {request.NewStartTime:hh\\:mm}");

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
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

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.CancelledByPatient, StatusActorRole.Patient))
            return BadRequest(new { message = "لا يمكن إلغاء هذا الموعد في حالته الحالية" });

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.CancelledByPatient,
            StatusActorRole.Patient,
            $"Patient:{appt.PatientPhone}",
            "CancelledByPatient",
            null
        );
        _notifications.QueueNotification(
            appt.PatientPhone,
            appt.Id,
            appt.BookingReference,
            "BookingCancelled",
            "تم إلغاء الموعد",
            "Appointment Cancelled",
            $"تم إلغاء الحجز رقم {appt.BookingReference} بنجاح.",
            $"Booking {appt.BookingReference} has been cancelled.");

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

    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    [HttpGet("clinics/{clinicId:int}/treatments")]
    public async Task<ActionResult<List<ClinicTreatmentDto>>> GetClinicTreatments(int clinicId, CancellationToken ct)
    {
        var clinicExists = await _db.Clinics.AsNoTracking().AnyAsync(c => c.Id == clinicId && c.IsActive, ct);
        if (!clinicExists)
            return NotFound(new { message = "العيادة غير موجودة" });

        var treatments = await _db.ClinicTreatments
            .AsNoTracking()
            .Where(t => t.ClinicId == clinicId && t.IsAvailable)
            .OrderBy(t => t.CategoryAr ?? "")
            .ThenBy(t => t.Id)
            .Select(t => new ClinicTreatmentDto(
                t.Id,
                t.ClinicId,
                t.NameAr,
                t.NameEn,
                t.CategoryAr,
                t.CategoryEn,
                t.DescriptionAr,
                t.DescriptionEn,
                t.PriceJod,
                t.DurationMinutes,
                t.IsAvailable))
            .ToListAsync(ct);

        return Ok(treatments);
    }

    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    [HttpGet("clinics/{clinicId:int}/reviews")]
    public async Task<ActionResult<ClinicReviewsSummaryDto>> GetClinicReviews(int clinicId, CancellationToken ct)
    {
        var clinicExists = await _db.Clinics.AsNoTracking().AnyAsync(c => c.Id == clinicId && c.IsActive, ct);
        if (!clinicExists)
            return NotFound(new { message = "العيادة غير موجودة" });

        var summary = await BuildReviewsSummaryAsync(
            _db.ClinicReviews
                .AsNoTracking()
                .Include(r => r.Doctor)
                .Where(r => r.ClinicId == clinicId),
            ct);
        return Ok(summary);
    }

    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    [HttpGet("doctors/{doctorId:int}/reviews")]
    public async Task<ActionResult<ClinicReviewsSummaryDto>> GetDoctorReviews(int doctorId, CancellationToken ct)
    {
        var doctorExists = await _db.Doctors.AsNoTracking().AnyAsync(d => d.Id == doctorId && d.IsActive, ct);
        if (!doctorExists)
            return NotFound(new { message = "الطبيب غير موجود" });

        var summary = await BuildReviewsSummaryAsync(
            _db.ClinicReviews
                .AsNoTracking()
                .Include(r => r.Doctor)
                .Where(r => r.DoctorId == doctorId),
            ct);
        return Ok(summary);
    }

    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Patient")]
    [HttpPost("clinics/{clinicId:int}/reviews")]
    public async Task<IActionResult> UpsertClinicReview(
        int clinicId,
        [FromBody] UpsertReviewRequest request,
        CancellationToken ct)
    {
        var patientPhone = User.FindFirst("patientPhone")?.Value?.Trim();
        if (string.IsNullOrWhiteSpace(patientPhone))
            return Unauthorized(new { message = "يرجى تسجيل الدخول بحساب مريض لإضافة تقييم" });

        if (request.Rating is < 1 or > 5)
            return BadRequest(new { message = "التقييم يجب أن يكون بين 1 و 5 نجوم" });

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId && c.IsActive, ct);
        if (clinic == null)
            return NotFound(new { message = "العيادة غير موجودة" });

        Doctor? targetDoctor = null;
        if (request.DoctorId.HasValue)
        {
            targetDoctor = await _db.Doctors
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == request.DoctorId.Value && d.ClinicId == clinicId && d.IsActive, ct);
            if (targetDoctor == null)
                return BadRequest(new { message = "الطبيب المحدد غير تابع لهذه العيادة" });
        }

        int? patientAccountId = int.TryParse(User.FindFirst("patientId")?.Value, out var parsedId) ? parsedId : null;
        var reviewerName = User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value?.Trim();
        if (patientAccountId.HasValue)
        {
            var account = await _db.PatientAccounts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientAccountId.Value, ct);
            if (account != null && !string.IsNullOrWhiteSpace(account.FullName))
                reviewerName = account.FullName.Trim();
        }
        if (string.IsNullOrWhiteSpace(reviewerName))
            reviewerName = "مراجع";

        var cleanComment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        if (cleanComment != null && cleanComment.Length > 1000)
            cleanComment = cleanComment[..1000];

        var existing = await _db.ClinicReviews.FirstOrDefaultAsync(
            r => r.ClinicId == clinicId && r.DoctorId == request.DoctorId && r.PatientPhone == patientPhone,
            ct);

        var isNew = existing == null;
        if (existing == null)
        {
            existing = new ClinicReview
            {
                ClinicId = clinicId,
                DoctorId = request.DoctorId,
                PatientAccountId = patientAccountId,
                ReviewerName = reviewerName,
                PatientPhone = patientPhone,
                Rating = request.Rating,
                Comment = cleanComment,
                CreatedAt = DateTime.UtcNow
            };
            _db.ClinicReviews.Add(existing);
        }
        else
        {
            existing.ReviewerName = reviewerName;
            existing.PatientAccountId ??= patientAccountId;
            existing.Rating = request.Rating;
            existing.Comment = cleanComment;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        await RecalculateClinicRatingAsync(clinic, ct);

        var dto = new ClinicReviewDto(
            existing.Id,
            existing.ClinicId,
            existing.DoctorId,
            targetDoctor?.FullNameAr,
            existing.ReviewerName,
            existing.Rating,
            existing.Comment,
            existing.CreatedAt,
            IsOwnedByCaller: true);

        return isNew
            ? CreatedAtAction(nameof(GetClinicReviews), new { clinicId }, new { review = dto, clinicRating = clinic.Rating })
            : Ok(new { review = dto, clinicRating = clinic.Rating });
    }

    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Patient")]
    [HttpDelete("reviews/{reviewId:int}")]
    public async Task<IActionResult> DeleteReview(int reviewId, CancellationToken ct)
    {
        var patientPhone = User.FindFirst("patientPhone")?.Value?.Trim();
        if (string.IsNullOrWhiteSpace(patientPhone))
            return Unauthorized();

        var review = await _db.ClinicReviews.FirstOrDefaultAsync(r => r.Id == reviewId, ct);
        if (review == null)
            return NotFound(new { message = "التقييم غير موجود" });

        if (review.PatientPhone != patientPhone)
            return Forbid();

        var clinicId = review.ClinicId;
        _db.ClinicReviews.Remove(review);
        await _db.SaveChangesAsync(ct);

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId, ct);
        if (clinic != null)
            await RecalculateClinicRatingAsync(clinic, ct);

        return Ok(new { message = "تم حذف التقييم بنجاح", reviewId });
    }

    private async Task<ClinicReviewsSummaryDto> BuildReviewsSummaryAsync(
        IQueryable<ClinicReview> query,
        CancellationToken ct)
    {
        var callerPhone = User.IsInRole("Patient") ? User.FindFirst("patientPhone")?.Value?.Trim() : null;
        var rows = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Select(r => new
            {
                r.Id,
                r.ClinicId,
                r.DoctorId,
                DoctorNameAr = r.Doctor != null ? r.Doctor.FullNameAr : null,
                r.ReviewerName,
                r.PatientPhone,
                r.Rating,
                r.Comment,
                r.CreatedAt
            })
            .ToListAsync(ct);

        var total = rows.Count;
        var avg = total == 0 ? 0.0 : Math.Round(rows.Average(r => (double)r.Rating), 1);
        var dist = new Dictionary<int, int>
        {
            [5] = rows.Count(r => r.Rating == 5),
            [4] = rows.Count(r => r.Rating == 4),
            [3] = rows.Count(r => r.Rating == 3),
            [2] = rows.Count(r => r.Rating == 2),
            [1] = rows.Count(r => r.Rating == 1)
        };

        var reviews = rows.Select(r => new ClinicReviewDto(
            r.Id,
            r.ClinicId,
            r.DoctorId,
            r.DoctorNameAr,
            r.ReviewerName,
            r.Rating,
            r.Comment,
            r.CreatedAt,
            !string.IsNullOrEmpty(callerPhone) && r.PatientPhone == callerPhone)).ToList();

        return new ClinicReviewsSummaryDto(avg, total, dist, reviews);
    }

    private async Task RecalculateClinicRatingAsync(Clinic clinic, CancellationToken ct)
    {
        var ratings = await _db.ClinicReviews
            .AsNoTracking()
            .Where(r => r.ClinicId == clinic.Id)
            .Select(r => r.Rating)
            .ToListAsync(ct);

        if (ratings.Count > 0)
        {
            clinic.Rating = Math.Round(ratings.Average(r => (double)r), 1);
            await _db.SaveChangesAsync(ct);
        }
    }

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
