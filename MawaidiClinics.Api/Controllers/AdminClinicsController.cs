using System.ComponentModel.DataAnnotations;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = MawaidiPolicies.SuperAdminOnly)]
[EnableRateLimiting(MawaidiRateLimitPolicies.AdminApi)]
public class AdminClinicsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAuditLogService _audit;

    public AdminClinicsController(AppDbContext db, IAuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public record CreateDoctorRequest(
        int ClinicId,
        int SpecialtyId,
        [Required] string FullNameAr,
        string TitleAr,
        decimal ConsultationFeeJod,
        int SlotDurationMinutes,
        string? ExternalClinicDoctorId
    );

    public record SetDoctorScheduleRequest(
        DayOfWeek DayOfWeek,
        TimeSpan StartTime,
        TimeSpan EndTime,
        TimeSpan? BreakStart,
        TimeSpan? BreakEnd,
        bool IsWorkingDay
    );

    public record AddDoctorTimeOffRequest(
        [Required] DateOnly Date,
        TimeSpan? StartTime,
        TimeSpan? EndTime,
        string? ReasonAr
    );

    [HttpPost("doctors")]
    public async Task<IActionResult> CreateDoctor([FromBody] CreateDoctorRequest req, CancellationToken ct)
    {
        var clinicExists = await _db.Clinics.AnyAsync(c => c.Id == req.ClinicId, ct);
        if (!clinicExists)
            return NotFound(new { message = "العيادة غير موجودة" });

        var specialtyExists = await _db.Specialties.AnyAsync(s => s.Id == req.SpecialtyId, ct);
        if (!specialtyExists)
            return BadRequest(new { message = "التخصص غير موجود" });

        var doctor = new Doctor
        {
            ClinicId = req.ClinicId,
            SpecialtyId = req.SpecialtyId,
            FullNameAr = req.FullNameAr.Trim(),
            TitleAr = req.TitleAr?.Trim() ?? "",
            ConsultationFeeJod = Math.Max(0, req.ConsultationFeeJod),
            SlotDurationMinutes = Math.Clamp(req.SlotDurationMinutes <= 0 ? 30 : req.SlotDurationMinutes, 10, 180),
            ExternalClinicDoctorId = req.ExternalClinicDoctorId?.Trim()
        };

        _db.Doctors.Add(doctor);
        await _db.SaveChangesAsync(ct);

        foreach (DayOfWeek day in Enum.GetValues<DayOfWeek>())
        {
            var isWork = day != DayOfWeek.Friday && day != DayOfWeek.Saturday;
            _db.DoctorSchedules.Add(new DoctorSchedule
            {
                DoctorId = doctor.Id,
                DayOfWeek = day,
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(17, 0, 0),
                IsWorkingDay = isWork
            });
        }
        await _db.SaveChangesAsync(ct);

        await _audit.LogHttpActorAsync("AdminDoctorCreated", "Doctor", doctor.Id.ToString(), "Success", doctor.ClinicId, new { doctor.FullNameAr }, ct);
        return Ok(new
        {
            doctor.Id,
            doctor.ClinicId,
            doctor.SpecialtyId,
            doctor.FullNameAr,
            doctor.TitleAr,
            doctor.ConsultationFeeJod,
            doctor.SlotDurationMinutes,
            doctor.ExternalClinicDoctorId,
            doctor.IsActive
        });
    }

    [HttpGet("doctors/{doctorId:int}/schedule")]
    public async Task<IActionResult> GetDoctorSchedule(int doctorId, CancellationToken ct)
    {
        var doctor = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Schedules)
            .Include(d => d.TimeOffs)
            .FirstOrDefaultAsync(d => d.Id == doctorId, ct);

        if (doctor == null)
            return NotFound(new { message = "الطبيب غير موجود" });

        return Ok(new
        {
            doctorId = doctor.Id,
            doctor.FullNameAr,
            doctor.IsActive,
            schedules = doctor.Schedules
                .OrderBy(s => s.DayOfWeek)
                .Select(s => new
                {
                    dayOfWeek = (int)s.DayOfWeek,
                    startTime = s.StartTime.ToString(@"hh\:mm"),
                    endTime = s.EndTime.ToString(@"hh\:mm"),
                    breakStart = s.BreakStart?.ToString(@"hh\:mm"),
                    breakEnd = s.BreakEnd?.ToString(@"hh\:mm"),
                    s.IsWorkingDay
                }),
            timeOffs = doctor.TimeOffs
                .OrderBy(t => t.Date)
                .ThenBy(t => t.StartTime)
                .Select(t => new
                {
                    t.Id,
                    date = t.Date.ToString("yyyy-MM-dd"),
                    startTime = t.StartTime?.ToString(@"hh\:mm"),
                    endTime = t.EndTime?.ToString(@"hh\:mm"),
                    t.ReasonAr
                })
        });
    }

    [HttpPut("doctors/{doctorId:int}/schedule")]
    public async Task<IActionResult> UpsertSchedule(int doctorId, [FromBody] SetDoctorScheduleRequest req, CancellationToken ct)
    {
        var doctor = await _db.Doctors.FirstOrDefaultAsync(d => d.Id == doctorId, ct);
        if (doctor == null)
            return NotFound(new { message = "الطبيب غير موجود" });

        if (!Enum.IsDefined(typeof(DayOfWeek), req.DayOfWeek))
            return BadRequest(new { message = "اليوم المختار غير صالح" });

        if (req.IsWorkingDay && req.StartTime >= req.EndTime)
            return BadRequest(new { message = "ساعة البداية يجب أن تكون قبل ساعة النهاية" });

        if (req.BreakStart.HasValue && req.BreakEnd.HasValue && req.BreakStart.Value >= req.BreakEnd.Value)
            return BadRequest(new { message = "بداية الاستراحة يجب أن تكون قبل نهايتها" });

        var existing = await _db.DoctorSchedules
            .FirstOrDefaultAsync(s => s.DoctorId == doctorId && s.DayOfWeek == req.DayOfWeek, ct);

        if (existing == null)
        {
            existing = new DoctorSchedule { DoctorId = doctorId, DayOfWeek = req.DayOfWeek };
            _db.DoctorSchedules.Add(existing);
        }

        existing.StartTime = req.StartTime;
        existing.EndTime = req.EndTime;
        existing.BreakStart = req.BreakStart;
        existing.BreakEnd = req.BreakEnd;
        existing.IsWorkingDay = req.IsWorkingDay;

        await _db.SaveChangesAsync(ct);
        await _audit.LogHttpActorAsync("AdminScheduleUpdated", "DoctorSchedule", doctorId.ToString(), "Success", doctor.ClinicId, new { dayOfWeek = req.DayOfWeek }, ct);

        return Ok(new
        {
            message = "تم حفظ جدول الدوام بنجاح",
            schedule = new
            {
                dayOfWeek = (int)existing.DayOfWeek,
                startTime = existing.StartTime.ToString(@"hh\:mm"),
                endTime = existing.EndTime.ToString(@"hh\:mm"),
                breakStart = existing.BreakStart?.ToString(@"hh\:mm"),
                breakEnd = existing.BreakEnd?.ToString(@"hh\:mm"),
                existing.IsWorkingDay
            }
        });
    }

    [HttpPost("doctors/{doctorId:int}/time-off")]
    public async Task<IActionResult> AddTimeOff(int doctorId, [FromBody] AddDoctorTimeOffRequest req, CancellationToken ct)
    {
        var doctor = await _db.Doctors.FirstOrDefaultAsync(d => d.Id == doctorId && d.IsActive, ct);
        if (doctor == null) return NotFound(new { message = "الطبيب غير موجود" });

        if (req.StartTime.HasValue && req.EndTime.HasValue && req.StartTime.Value >= req.EndTime.Value)
            return BadRequest(new { message = "وقت بداية الإجازة يجب أن يكون قبل نهايتها" });

        var timeOff = new DoctorTimeOff
        {
            DoctorId = doctorId,
            Date = req.Date,
            StartTime = req.StartTime,
            EndTime = req.EndTime,
            ReasonAr = req.ReasonAr?.Trim()
        };

        _db.DoctorTimeOffs.Add(timeOff);
        await _db.SaveChangesAsync(ct);
        await _audit.LogHttpActorAsync("AdminTimeOffAdded", "DoctorTimeOff", timeOff.Id.ToString(), "Success", doctor.ClinicId, new { doctorId, date = req.Date }, ct);

        return Ok(new
        {
            message = "تم تسجيل الإجازة بنجاح",
            timeOff = new
            {
                timeOff.Id,
                date = timeOff.Date.ToString("yyyy-MM-dd"),
                startTime = timeOff.StartTime?.ToString(@"hh\:mm"),
                endTime = timeOff.EndTime?.ToString(@"hh\:mm"),
                timeOff.ReasonAr
            }
        });
    }

    [HttpDelete("doctors/{doctorId:int}/time-off/{timeOffId:int}")]
    public async Task<IActionResult> DeleteTimeOff(int doctorId, int timeOffId, CancellationToken ct)
    {
        var timeOff = await _db.DoctorTimeOffs
            .Include(t => t.Doctor)
            .FirstOrDefaultAsync(t => t.Id == timeOffId && t.DoctorId == doctorId, ct);
        if (timeOff == null)
            return NotFound(new { message = "سجل الإجازة غير موجود" });

        var clinicId = timeOff.Doctor?.ClinicId;
        _db.DoctorTimeOffs.Remove(timeOff);
        await _db.SaveChangesAsync(ct);
        await _audit.LogHttpActorAsync("AdminTimeOffDeleted", "DoctorTimeOff", timeOffId.ToString(), "Success", clinicId, new { doctorId }, ct);

        return Ok(new { message = "تم حذف الإجازة بنجاح", timeOffId });
    }
}
