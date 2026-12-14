using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Portal;

public class PortalDoctorsController : PortalControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IMediaStorageService _media;
    private readonly IAuditLogService _audit;

    public PortalDoctorsController(
        AppDbContext db,
        IJordanTimeProvider timeProvider,
        IMediaStorageService media,
        IAuditLogService audit)
    {
        _db = db;
        _timeProvider = timeProvider;
        _media = media;
        _audit = audit;
    }

    private async Task<(Doctor? Doctor, IActionResult? ErrorResult)> FindOwnedDoctorAsync(
        int doctorId,
        int clinicId,
        bool includeRelations,
        CancellationToken ct)
    {
        IQueryable<Doctor> query = _db.Doctors;
        if (includeRelations)
        {
            query = query
                .AsSplitQuery()
                .Include(d => d.Specialty)
                .Include(d => d.Schedules)
                .Include(d => d.TimeOffs);
        }

        var doctor = await query.FirstOrDefaultAsync(d => d.Id == doctorId, ct);
        if (doctor == null)
            return (null, NotFound(new { message = "الطبيب غير موجود" }));

        if (doctor.ClinicId != clinicId)
            return (null, Forbid());

        return (doctor, null);
    }

    [HttpGet("doctors")]
    public async Task<IActionResult> GetPortalDoctors(CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var jordanToday = _timeProvider.JordanToday;
        var docs = await _db.Doctors
            .AsNoTracking()
            .AsSplitQuery()
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .Include(d => d.TimeOffs)
            .Where(d => d.ClinicId == clinicId.Value)
            .OrderByDescending(d => d.IsActive)
            .ThenBy(d => d.Id)
            .ToListAsync(ct);

        return Ok(docs.Select(d => PortalDtoMappers.MapPortalDoctorDto(d, jordanToday)));
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPost("doctors/upload-photo")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadDoctorPhoto(IFormFile? file, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var result = await _media.SaveDoctorPhotoAsync(clinicId.Value, file, ct);
        if (!result.Succeeded)
            return BadRequest(new { message = result.ErrorMessageAr });

        return Ok(new
        {
            photoUrl = result.RelativeUrl,
            message = "تم رفع الصورة الشخصية بنجاح"
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPost("doctors")]
    public async Task<IActionResult> CreateDoctor([FromBody] PortalUpsertDoctorRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var specialty = await _db.Specialties.FirstOrDefaultAsync(s => s.Id == req.SpecialtyId, ct);
        if (specialty == null)
            return BadRequest(new { message = "التخصص المختار غير موجود" });

        var photoCheck = UrlSecurityValidator.ValidatePhotoUrl(req.PhotoUrl);
        if (!photoCheck.IsValid)
            return BadRequest(new { message = photoCheck.ErrorMessageAr });

        var doctor = new Doctor
        {
            ClinicId = clinicId.Value,
            SpecialtyId = specialty.Id,
            FullNameAr = req.FullNameAr.Trim(),
            TitleAr = (req.TitleAr ?? "").Trim(),
            ConsultationFeeJod = Math.Max(0, req.ConsultationFeeJod),
            SlotDurationMinutes = Math.Clamp(req.SlotDurationMinutes <= 0 ? 30 : req.SlotDurationMinutes, 10, 180),
            BioAr = string.IsNullOrWhiteSpace(req.BioAr) ? null : req.BioAr.Trim(),
            ExperienceYears = req.ExperienceYears,
            PhotoUrl = photoCheck.NormalizedUrl,
            IsActive = req.IsActive ?? true
        };

        _db.Doctors.Add(doctor);
        await _db.SaveChangesAsync(ct);

        ScheduleValidationHelper.AddDefaultWeeklySchedules(_db, doctor.Id);
        await _db.SaveChangesAsync(ct);

        var loaded = await _db.Doctors
            .AsNoTracking()
            .AsSplitQuery()
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .Include(d => d.TimeOffs)
            .FirstAsync(d => d.Id == doctor.Id, ct);

        await _audit.LogHttpActorAsync("DoctorCreated", "Doctor", doctor.Id.ToString(), "Success", clinicId, new { doctor.FullNameAr }, ct);

        return CreatedAtAction(nameof(GetPortalDoctors), new
        {
            message = "تمت إضافة الطبيب بنجاح",
            doctor = PortalDtoMappers.MapPortalDoctorDto(loaded, _timeProvider.JordanToday)
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPut("doctors/{doctorId:int}")]
    public async Task<IActionResult> UpdateDoctor(int doctorId, [FromBody] PortalUpsertDoctorRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: true, ct);
        if (err != null || doctor == null) return err!;

        var specialty = await _db.Specialties.FirstOrDefaultAsync(s => s.Id == req.SpecialtyId, ct);
        if (specialty == null)
            return BadRequest(new { message = "التخصص المختار غير موجود" });

        var photoCheck = UrlSecurityValidator.ValidatePhotoUrl(req.PhotoUrl);
        if (!photoCheck.IsValid)
            return BadRequest(new { message = photoCheck.ErrorMessageAr });

        doctor.SpecialtyId = specialty.Id;
        doctor.Specialty = specialty;
        doctor.FullNameAr = req.FullNameAr.Trim();
        doctor.TitleAr = (req.TitleAr ?? "").Trim();
        doctor.ConsultationFeeJod = Math.Max(0, req.ConsultationFeeJod);
        doctor.SlotDurationMinutes = Math.Clamp(req.SlotDurationMinutes <= 0 ? 30 : req.SlotDurationMinutes, 10, 180);
        doctor.BioAr = string.IsNullOrWhiteSpace(req.BioAr) ? null : req.BioAr.Trim();
        doctor.ExperienceYears = req.ExperienceYears;
        doctor.PhotoUrl = photoCheck.NormalizedUrl;
        if (req.IsActive.HasValue)
            doctor.IsActive = req.IsActive.Value;

        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "تم تحديث بيانات الطبيب بنجاح",
            doctor = PortalDtoMappers.MapPortalDoctorDto(doctor, _timeProvider.JordanToday)
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPatch("doctors/{doctorId:int}/status")]
    public async Task<IActionResult> ToggleDoctorStatus(int doctorId, [FromBody] PortalDoctorStatusRequest? req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: false, ct);
        if (err != null || doctor == null) return err!;

        doctor.IsActive = req?.IsActive ?? !doctor.IsActive;
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = doctor.IsActive ? "تم تفعيل الطبيب" : "تم إيقاف الطبيب",
            doctor.Id,
            doctor.IsActive
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPut("doctors/{doctorId:int}/schedules")]
    public async Task<IActionResult> UpdateDoctorSchedules(
        int doctorId,
        [FromBody] PortalUpdateDoctorSchedulesRequest req,
        CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: true, ct);
        if (err != null || doctor == null) return err!;

        foreach (var item in req.Schedules)
        {
            if (item.DayOfWeek < 0 || item.DayOfWeek > 6)
                return BadRequest(new { message = "رقم اليوم غير صالح" });

            var winErr = ScheduleValidationHelper.ValidateScheduleWindow(
                item.IsWorkingDay, item.StartTime, item.EndTime, item.BreakStart, item.BreakEnd);
            if (winErr != null)
                return BadRequest(new { message = winErr });
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            foreach (var item in req.Schedules)
            {
                var dow = (DayOfWeek)item.DayOfWeek;
                var existing = doctor.Schedules.FirstOrDefault(s => s.DayOfWeek == dow);
                if (existing == null)
                {
                    existing = new DoctorSchedule { DoctorId = doctor.Id, DayOfWeek = dow };
                    _db.DoctorSchedules.Add(existing);
                }

                existing.StartTime = item.StartTime;
                existing.EndTime = item.EndTime;
                existing.BreakStart = item.BreakStart;
                existing.BreakEnd = item.BreakEnd;
                existing.IsWorkingDay = item.IsWorkingDay;
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });

        var updated = await _db.Doctors
            .AsNoTracking()
            .AsSplitQuery()
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .Include(d => d.TimeOffs)
            .FirstAsync(d => d.Id == doctor.Id, ct);

        return Ok(new
        {
            message = "تم حفظ جدول دوام الطبيب بنجاح",
            doctor = PortalDtoMappers.MapPortalDoctorDto(updated, _timeProvider.JordanToday)
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPost("doctors/{doctorId:int}/leaves")]
    public async Task<IActionResult> AddDoctorLeave(
        int doctorId,
        [FromBody] PortalAddDoctorLeaveRequest req,
        CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: false, ct);
        if (err != null || doctor == null) return err!;

        var leaveErr = ScheduleValidationHelper.ValidateLeaveWindow(req.StartTime, req.EndTime);
        if (leaveErr != null)
            return BadRequest(new { message = leaveErr });

        var leave = new DoctorTimeOff
        {
            DoctorId = doctor.Id,
            Date = req.Date,
            StartTime = req.StartTime,
            EndTime = req.EndTime,
            ReasonAr = string.IsNullOrWhiteSpace(req.ReasonAr) ? "إجازة / توقف مجدول" : req.ReasonAr.Trim()
        };

        _db.DoctorTimeOffs.Add(leave);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "تمت إضافة الإجازة للطبيب بنجاح",
            leave = new
            {
                leave.Id,
                leave.Date,
                startTime = leave.StartTime?.ToString(@"hh\:mm"),
                endTime = leave.EndTime?.ToString(@"hh\:mm"),
                leave.ReasonAr
            }
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpDelete("doctors/{doctorId:int}/leaves/{leaveId:int}")]
    public async Task<IActionResult> DeleteDoctorLeave(int doctorId, int leaveId, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: false, ct);
        if (err != null || doctor == null) return err!;

        var leave = await _db.DoctorTimeOffs
            .FirstOrDefaultAsync(t => t.Id == leaveId && t.DoctorId == doctor.Id, ct);
        if (leave == null)
            return NotFound(new { message = "سجل الإجازة غير موجود" });

        _db.DoctorTimeOffs.Remove(leave);
        await _db.SaveChangesAsync(ct);

        return Ok(new { message = "تم حذف الإجازة بنجاح", leaveId });
    }
}
