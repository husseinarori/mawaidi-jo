using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Services;

public interface ISlotEngineService
{
    Task<List<TimeSlotDto>> GetSlotsForDoctorAsync(int doctorId, DateOnly date, CancellationToken ct = default, int? excludeAppointmentId = null);
    Task<bool> IsSlotAvailableAsync(int doctorId, DateOnly date, TimeSpan startTime, TimeSpan endTime, CancellationToken ct = default, int? excludeAppointmentId = null);
}

public class SlotEngineService : ISlotEngineService
{
    private readonly AppDbContext _db;

    public SlotEngineService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<TimeSlotDto>> GetSlotsForDoctorAsync(
        int doctorId,
        DateOnly date,
        CancellationToken ct = default,
        int? excludeAppointmentId = null)
    {
        var doctor = await _db.Doctors
            .Include(d => d.Schedules)
            .FirstOrDefaultAsync(d => d.Id == doctorId && d.IsActive, ct);

        if (doctor == null)
            return new List<TimeSlotDto>();

        var schedule = doctor.Schedules.FirstOrDefault(s => s.DayOfWeek == date.DayOfWeek && s.IsWorkingDay);
        if (schedule == null)
            return new List<TimeSlotDto>();

        var timeOffs = await _db.DoctorTimeOffs
            .Where(t => t.DoctorId == doctorId && t.Date == date)
            .ToListAsync(ct);

        if (timeOffs.Any(t => t.StartTime == null || t.EndTime == null))
            return new List<TimeSlotDto>();

        var slotLength = TimeSpan.FromMinutes(Math.Max(10, doctor.SlotDurationMinutes));

        var bookedQuery = _db.Appointments
            .Where(a => a.DoctorId == doctorId
                     && a.AppointmentDate == date
                     && a.Status != AppointmentStatus.CancelledByPatient
                     && a.Status != AppointmentStatus.CancelledByClinic
                     && a.Status != AppointmentStatus.RejectedByClinic);

        if (excludeAppointmentId.HasValue)
            bookedQuery = bookedQuery.Where(a => a.Id != excludeAppointmentId.Value);

        var bookedAppointments = await bookedQuery
            .Select(a => new { a.StartTime, a.EndTime })
            .ToListAsync(ct);

        var jordanTz = GetJordanTimeZone();
        var nowJordan = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, jordanTz);
        var todayJordan = DateOnly.FromDateTime(nowJordan);
        var currentTimeJordan = nowJordan.TimeOfDay;

        var slots = new List<TimeSlotDto>();
        var cursor = schedule.StartTime;

        while (cursor + slotLength <= schedule.EndTime)
        {
            var slotEnd = cursor + slotLength;

            bool overlapsBreak = schedule.BreakStart.HasValue
                                 && schedule.BreakEnd.HasValue
                                 && cursor < schedule.BreakEnd.Value
                                 && slotEnd > schedule.BreakStart.Value;

            bool overlapsTimeOff = timeOffs.Any(t =>
                t.StartTime.HasValue && t.EndTime.HasValue &&
                cursor < t.EndTime.Value && slotEnd > t.StartTime.Value);

            bool overlapsBooked = bookedAppointments.Any(b =>
                cursor < b.EndTime && slotEnd > b.StartTime);

            bool isPast = date < todayJordan || (date == todayJordan && cursor <= currentTimeJordan);

            bool isAvailable = !overlapsBreak && !overlapsTimeOff && !overlapsBooked && !isPast;

            slots.Add(new TimeSlotDto(
                StartTime: cursor.ToString(@"hh\:mm"),
                EndTime: slotEnd.ToString(@"hh\:mm"),
                IsAvailable: isAvailable
            ));

            cursor = slotEnd;
        }

        return slots;
    }

    public async Task<bool> IsSlotAvailableAsync(
        int doctorId,
        DateOnly date,
        TimeSpan startTime,
        TimeSpan endTime,
        CancellationToken ct = default,
        int? excludeAppointmentId = null)
    {
        var allSlots = await GetSlotsForDoctorAsync(doctorId, date, ct, excludeAppointmentId);
        var startStr = startTime.ToString(@"hh\:mm");
        var endStr = endTime.ToString(@"hh\:mm");
        return allSlots.Any(s => s.StartTime == startStr && s.EndTime == endStr && s.IsAvailable);
    }

    private static TimeZoneInfo GetJordanTimeZone()
    {
        foreach (var id in new[] { "Jordan Standard Time", "Asia/Amman" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch { }
        }
        return TimeZoneInfo.Utc;
    }
}