using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Public;

[ApiController]
[Route("api/v1")]
public class CatalogController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISlotEngineService _slotEngine;
    private readonly IJordanTimeProvider _timeProvider;

    public CatalogController(
        AppDbContext db,
        ISlotEngineService slotEngine,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _slotEngine = slotEngine;
        _timeProvider = timeProvider;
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
            query = query.Where(c => c.CityAreaId == cityAreaId.Value);

        if (specialtyId.HasValue && specialtyId.Value > 0)
            query = query.Where(c => c.Doctors.Any(d => d.IsActive && d.SpecialtyId == specialtyId.Value));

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
        var jordanNow = _timeProvider.JordanNow;
        var result = clinics.Select(c => DomainMappers.ToClinicSummaryDto(c, jordanNow)).ToList();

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

    [AllowAnonymous]
    [HttpGet("clinics/{clinicId:int}")]
    public async Task<IActionResult> GetClinicDetails(int clinicId, CancellationToken ct)
    {
        var clinic = await _db.Clinics
            .AsNoTracking()
            .AsSplitQuery()
            .Include(c => c.CityArea)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Specialty)
            .Include(c => c.Doctors.Where(d => d.IsActive))
                .ThenInclude(d => d.Schedules)
            .FirstOrDefaultAsync(c => c.Id == clinicId && c.IsActive, ct);

        if (clinic == null)
            return NotFound(new { message = "العيادة غير موجودة" });

        var summary = DomainMappers.ToClinicSummaryDto(clinic, _timeProvider.JordanNow);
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
                t.Id, t.ClinicId, t.NameAr, t.NameEn, t.CategoryAr, t.CategoryEn,
                t.DescriptionAr, t.DescriptionEn, t.PriceJod, t.DurationMinutes, t.IsAvailable))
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
            .AsSplitQuery()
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
            .AsNoTracking()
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

        // Ignore untrusted arbitrary durationMinutes; derive duration from clinic treatment or doctor's configured duration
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
                t.Id, t.ClinicId, t.NameAr, t.NameEn, t.CategoryAr, t.CategoryEn,
                t.DescriptionAr, t.DescriptionEn, t.PriceJod, t.DurationMinutes, t.IsAvailable))
            .ToListAsync(ct);

        return Ok(treatments);
    }
}
