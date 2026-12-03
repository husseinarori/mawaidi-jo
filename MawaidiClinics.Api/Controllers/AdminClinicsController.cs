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
        var expectedKey = _config["AdminApiKey"] ?? "mawaidi_admin_secret_2026";
        var providedKey = Request.Headers["X-Admin-Key"].ToString();
        return !string.IsNullOrWhiteSpace(providedKey) && providedKey == expectedKey;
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

    [HttpPut("doctors/{doctorId:int}/schedule")]
    public async Task<IActionResult> UpsertSchedule(int doctorId, [FromBody] SetDoctorScheduleRequest req, CancellationToken ct)
    {
        if (!IsAuthorized())
            return Unauthorized(new { message = "صلاحية الإدارة غير مصرح بها (X-Admin-Key مطلوب)" });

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
        return Ok(existing);
    }

    [HttpPost("doctors/{doctorId:int}/time-off")]
    public async Task<IActionResult> AddTimeOff(int doctorId, [FromBody] AddDoctorTimeOffRequest req, CancellationToken ct)
    {
        if (!IsAuthorized())
            return Unauthorized(new { message = "صلاحية الإدارة غير مصرح بها (X-Admin-Key مطلوب)" });

        var docExists = await _db.Doctors.AnyAsync(d => d.Id == doctorId && d.IsActive, ct);
        if (!docExists) return NotFound(new { message = "الطبيب غير موجود" });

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
        return Ok(timeOff);
    }
}
