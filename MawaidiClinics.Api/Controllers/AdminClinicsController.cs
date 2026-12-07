using System.ComponentModel.DataAnnotations;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
public class AdminClinicsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public AdminClinicsController(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    private bool IsAuthorized()
    {
        var expectedKey = _config["AdminApiKey"];
        if (string.IsNullOrWhiteSpace(expectedKey))
            return false;

        var providedKey = Request.Headers["X-Admin-Key"].ToString();
        return !string.IsNullOrWhiteSpace(providedKey) &&
               string.Equals(providedKey, expectedKey, StringComparison.Ordinal);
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
        if (!IsAuthorized())
            return Unauthorized(new { message = "صلاحية الإدارة غير مصرح بها (X-Admin-Key مطلوب)" });

        var doctor = new Doctor
        {
            ClinicId = req.ClinicId,
            SpecialtyId = req.SpecialtyId,
            FullNameAr = req.FullNameAr.Trim(),
            TitleAr = req.TitleAr?.Trim() ?? "",
            ConsultationFeeJod = req.ConsultationFeeJod,
            SlotDurationMinutes = req.SlotDurationMinutes <= 0 ? 30 : req.SlotDurationMinutes,
            ExternalClinicDoctorId = req.ExternalClinicDoctorId?.Trim()
        };

        _db.Doctors.Add(doctor);
        await _db.SaveChangesAsync(ct);

        // إنشاء جدول دوام افتراضي تلقائي (الأحد إلى الخميس 09:00 - 17:00) لتجنب ظهور الطبيب بدون مواعيد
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

        return Ok(doctor);
    }

    [HttpGet("doctors/{doctorId:int}/schedule")]
    public async Task<IActionResult> GetDoctorSchedule(int doctorId, CancellationToken ct)
    {
        if (!IsAuthorized())
            return Unauthorized(new { message = "صلاحية الإدارة غير مصرح بها (X-Admin-Key مطلوب)" });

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
        if (!IsAuthorized())
            return Unauthorized(new { message = "صلاحية الإدارة غير مصرح بها (X-Admin-Key مطلوب)" });

        var docExists = await _db.Doctors.AnyAsync(d => d.Id == doctorId, ct);
        if (!docExists)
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
        if (!IsAuthorized())
            return Unauthorized(new { message = "صلاحية الإدارة غير مصرح بها (X-Admin-Key مطلوب)" });

        var docExists = await _db.Doctors.AnyAsync(d => d.Id == doctorId && d.IsActive, ct);
        if (!docExists) return NotFound(new { message = "الطبيب غير موجود" });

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
        if (!IsAuthorized())
            return Unauthorized(new { message = "صلاحية الإدارة غير مصرح بها (X-Admin-Key مطلوب)" });

        var timeOff = await _db.DoctorTimeOffs
            .FirstOrDefaultAsync(t => t.Id == timeOffId && t.DoctorId == doctorId, ct);
        if (timeOff == null)
            return NotFound(new { message = "سجل الإجازة غير موجود" });

        _db.DoctorTimeOffs.Remove(timeOff);
        await _db.SaveChangesAsync(ct);
        return Ok(new { message = "تم حذف الإجازة بنجاح", timeOffId });
    }
}
