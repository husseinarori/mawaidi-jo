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
[Route("api/v1")]
public class PatientBookingController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISlotEngineService _slotEngine;
    private readonly IBookingTransactionService _bookingTx;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IAuditLogService? _audit;

    public PatientBookingController(
        AppDbContext db,
        ISlotEngineService slotEngine,
        IBookingTransactionService bookingTx,
        IJordanTimeProvider? timeProvider = null,
        IAuditLogService? audit = null)
    {
        _db = db;
        _slotEngine = slotEngine;
        _bookingTx = bookingTx;
        _timeProvider = timeProvider ?? new JordanTimeService();
        _audit = audit;
    }

    [AllowAnonymous]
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

    [AllowAnonymous]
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

    [AllowAnonymous]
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
        else if (result.Count > 200)
        {
            result = result.Take(200).ToList();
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

    [AllowAnonymous]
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

    [AllowAnonymous]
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

    [AllowAnonymous]
    [HttpGet("clinics/{clinicId:int}/doctors")]
    public async Task<ActionResult<List<DoctorDto>>> GetClinicDoctors(
        int clinicId,
        [FromQuery] int? specialtyId,
        CancellationToken ct)
    {
        var query = _db.Doctors
            .Include(d => d.Clinic)
            .Include(d => d.Specialty)
            .Where(d => d.ClinicId == clinicId && d.IsActive && d.Clinic != null && d.Clinic.IsActive);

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

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.SlotsRead)]
    [HttpGet("doctors/{doctorId:int}/slots")]
    public async Task<ActionResult<List<TimeSlotDto>>> GetDoctorSlots(
        int doctorId,
        [FromQuery] DateOnly date,
        [FromQuery] int? treatmentId = null,
        [FromQuery] int? durationMinutes = null,
        CancellationToken ct = default)
    {
        var doctor = await _db.Doctors
            .AsNoTracking()
            .Where(d => d.Id == doctorId && d.IsActive && d.Clinic != null && d.Clinic.IsActive)
            .Select(d => new { d.Id, d.ClinicId })
            .FirstOrDefaultAsync(ct);

        if (doctor == null)
            return NotFound(new { message = "الطبيب غير موجود" });

        // Ignore untrusted arbitrary durationMinutes; only derive duration from clinic treatment or doctor's configured duration
        int? durationOverride = null;
        if (treatmentId.HasValue)
        {
            var treatment = await _db.ClinicTreatments
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == treatmentId.Value && t.ClinicId == doctor.ClinicId && t.IsAvailable, ct);
            if (treatment == null)
                return NotFound(new { message = "الخدمة الطبية غير متاحة لهذه العيادة" });
            if (treatment.DurationMinutes.HasValue)
                durationOverride = treatment.DurationMinutes.Value;
        }

        var slots = await _slotEngine.GetSlotsForDoctorAsync(
            doctorId,
            date,
            ct,
            excludeAppointmentId: null,
            durationMinutesOverride: durationOverride);
        return Ok(slots);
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
            patientAccountId = int.TryParse(User.FindFirst("patientId")?.Value, out var pid) ? pid : null;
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
        {
            return StatusCode(result.HttpStatusCode, new
            {
                error = result.ErrorCode,
                message = result.ErrorMessageAr
            });
        }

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

        var callerId = int.TryParse(User.FindFirst("patientId")?.Value, out var pid) ? (int?)pid : null;
        var items = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.PatientPhone == callerPhone && (!a.PatientAccountId.HasValue || a.PatientAccountId == callerId))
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
            a.PatientPhone ??= callerPhone;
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

        var callerId = int.TryParse(User.FindFirst("patientId")?.Value, out var pid) ? (int?)pid : null;
        if (!string.Equals(appt.PatientPhone, callerPhone, StringComparison.Ordinal) ||
            (appt.PatientAccountId.HasValue && appt.PatientAccountId != callerId))
        {
            if (_audit != null)
            {
                await _audit.LogHttpActorAsync(
                    "CrossPatientIdorBlocked", "Appointment", appt.Id.ToString(), "Denied",
                    overrideClinicId: appt.ClinicId, details: new { endpoint = "get-by-ref" }, ct: ct);
            }
            return Forbid();
        }

        return Ok(ToAppointmentDto(
            appt,
            appt.Clinic?.NameAr ?? "",
            appt.Clinic?.GoogleMapsUrl,
            appt.Doctor?.FullNameAr ?? "",
            appt.Doctor?.Specialty?.NameAr ?? ""
        ));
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

        var callerId = int.TryParse(User.FindFirst("patientId")?.Value, out var pid) ? (int?)pid : null;
        if (!string.Equals(appt.PatientPhone, callerPhone, StringComparison.Ordinal) ||
            (appt.PatientAccountId.HasValue && appt.PatientAccountId != callerId))
        {
            if (_audit != null)
            {
                await _audit.LogHttpActorAsync(
                    "CrossPatientIdorBlocked", "Appointment", appt.Id.ToString(), "Denied",
                    overrideClinicId: appt.ClinicId, details: new { endpoint = "details" }, ct: ct);
            }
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
                previousStatusLabelAr = MapStatusAr(h.PreviousStatus),
                h.NewStatus,
                newStatusLabelAr = MapStatusAr(h.NewStatus),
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
            statusLabelAr = MapStatusAr(appt.Status),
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

        var callerId = int.TryParse(User.FindFirst("patientId")?.Value, out var pid) ? (int?)pid : null;
        var owner = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.BookingReference == reference)
            .Select(a => new { a.PatientPhone, a.PatientAccountId })
            .FirstOrDefaultAsync(ct);

        if (owner != null && (!string.Equals(owner.PatientPhone, callerPhone, StringComparison.Ordinal) ||
            (owner.PatientAccountId.HasValue && owner.PatientAccountId != callerId)))
        {
            if (_audit != null)
            {
                await _audit.LogHttpActorAsync(
                    "CrossPatientIdorBlocked", "Appointment", reference, "Denied",
                    details: new { endpoint = "reschedule" }, ct: ct);
            }
            return Forbid();
        }

        var result = await _bookingTx.RescheduleByPatientAsync(reference, request, ct);
        if (!result.Success)
        {
            return StatusCode(result.HttpStatusCode, new
            {
                error = result.ErrorCode,
                message = result.ErrorMessageAr
            });
        }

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

        var callerId = int.TryParse(User.FindFirst("patientId")?.Value, out var pid) ? (int?)pid : null;
        var owner = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.BookingReference == reference)
            .Select(a => new { a.PatientPhone, a.PatientAccountId })
            .FirstOrDefaultAsync(ct);

        if (owner != null && (!string.Equals(owner.PatientPhone, callerPhone, StringComparison.Ordinal) ||
            (owner.PatientAccountId.HasValue && owner.PatientAccountId != callerId)))
        {
            if (_audit != null)
            {
                await _audit.LogHttpActorAsync(
                    "CrossPatientIdorBlocked", "Appointment", reference, "Denied",
                    details: new { endpoint = "cancel" }, ct: ct);
            }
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
        return Ok(BookingTransactionService.ToAppointmentDto(
            appt,
            appt.Clinic?.NameAr ?? "",
            appt.Clinic?.GoogleMapsUrl,
            appt.Doctor?.FullNameAr ?? "",
            appt.Doctor?.Specialty?.NameAr ?? ""
        ));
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

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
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

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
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

    private static TimeZoneInfo GetJordanTz() => JordanTimeService.ResolveJordanTimeZone();
}
