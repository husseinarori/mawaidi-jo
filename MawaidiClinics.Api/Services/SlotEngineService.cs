using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Services;

public record SlotValidationResult(
    bool IsValid,
    string? ErrorCode,
    string? ErrorMessageAr,
    int HttpStatusCode = 200)
{
    public static SlotValidationResult Valid() => new(true, null, null, 200);
    public static SlotValidationResult Fail(string errorCode, string errorMessageAr, int httpStatusCode) =>
        new(false, errorCode, errorMessageAr, httpStatusCode);
}

public interface ISlotEngineService
{
    Task<List<TimeSlotDto>> GetSlotsForDoctorAsync(
        int doctorId,
        DateOnly date,
        CancellationToken ct = default,
        int? excludeAppointmentId = null,
        int? durationMinutesOverride = null);

    Task<bool> IsSlotAvailableAsync(
        int doctorId,
        DateOnly date,
        TimeSpan startTime,
        TimeSpan endTime,
        CancellationToken ct = default,
        int? excludeAppointmentId = null);

    Task<SlotValidationResult> ValidateSlotForBookingAsync(
        int doctorId,
        DateOnly date,
        TimeSpan startTime,
        TimeSpan endTime,
        int? excludeAppointmentId = null,
        bool requireScheduleGridAlignment = true,
        bool allowInProgressSlot = false,
        CancellationToken ct = default);
}

public class SlotEngineService : ISlotEngineService
{
    private readonly AppDbContext _db;
    private readonly IJordanTimeProvider _timeProvider;

    public SlotEngineService(AppDbContext db, IJordanTimeProvider? timeProvider = null)
    {
        _db = db;
        _timeProvider = timeProvider ?? new JordanTimeService();
    }

    public static bool IntervalsOverlap(TimeSpan startA, TimeSpan endA, TimeSpan startB, TimeSpan endB)
        => startA < endB && endA > startB;

    public static bool IsSlotBlockingStatus(AppointmentStatus status)
        => status is not (AppointmentStatus.CancelledByPatient
            or AppointmentStatus.CancelledByClinic
            or AppointmentStatus.RejectedByClinic);

    public async Task<List<TimeSlotDto>> GetSlotsForDoctorAsync(
        int doctorId,
        DateOnly date,
        CancellationToken ct = default,
        int? excludeAppointmentId = null,
        int? durationMinutesOverride = null)
    {
        var doctor = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Clinic)
            .Include(d => d.Schedules)
            .FirstOrDefaultAsync(d => d.Id == doctorId && d.IsActive && d.Clinic != null && d.Clinic.IsActive, ct);

        if (doctor == null)
            return new List<TimeSlotDto>();

        var schedule = doctor.Schedules.FirstOrDefault(s => s.DayOfWeek == date.DayOfWeek && s.IsWorkingDay);
        if (schedule == null || schedule.EndTime <= schedule.StartTime)
            return new List<TimeSlotDto>();

        var timeOffs = await _db.DoctorTimeOffs
            .AsNoTracking()
            .Where(t => t.DoctorId == doctorId && t.Date == date)
            .ToListAsync(ct);

        // Full-day leave blocks the entire day
        if (timeOffs.Any(t => t.StartTime == null || t.EndTime == null))
            return new List<TimeSlotDto>();

        var rawDuration = durationMinutesOverride ?? doctor.SlotDurationMinutes;
        var slotLength = TimeSpan.FromMinutes(Math.Clamp(rawDuration, 10, 240));
        var gridStep = TimeSpan.FromMinutes(Math.Clamp(doctor.SlotDurationMinutes, 10, 240));

        var bookedQuery = _db.Appointments
            .AsNoTracking()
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

        var slots = new List<TimeSlotDto>();
        var cursor = schedule.StartTime;
        var hasBreak = schedule.BreakStart.HasValue
            && schedule.BreakEnd.HasValue
            && schedule.BreakEnd.Value > schedule.BreakStart.Value;

        while (cursor + slotLength <= schedule.EndTime)
        {
            var slotEnd = cursor + slotLength;

            if (hasBreak && IntervalsOverlap(cursor, slotEnd, schedule.BreakStart!.Value, schedule.BreakEnd!.Value))
            {
                cursor = schedule.BreakEnd.Value > cursor ? schedule.BreakEnd.Value : cursor + gridStep;
                continue;
            }

            var hasTimeOff = timeOffs.Any(t =>
                t.StartTime.HasValue && t.EndTime.HasValue &&
                t.EndTime.Value > t.StartTime.Value &&
                IntervalsOverlap(cursor, slotEnd, t.StartTime.Value, t.EndTime.Value));

            var isBooked = bookedAppointments.Any(b => IntervalsOverlap(cursor, slotEnd, b.StartTime, b.EndTime));
            var isPast = _timeProvider.IsPastSlot(date, cursor);

            slots.Add(new TimeSlotDto(
                StartTime: cursor.ToString(@"hh\:mm"),
                EndTime: slotEnd.ToString(@"hh\:mm"),
                IsAvailable: !isPast && !hasTimeOff && !isBooked
            ));

            cursor += gridStep;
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
        var result = await ValidateSlotForBookingAsync(
            doctorId,
            date,
            startTime,
            endTime,
            excludeAppointmentId: excludeAppointmentId,
            requireScheduleGridAlignment: true,
            allowInProgressSlot: false,
            ct: ct);

        return result.IsValid;
    }

    public async Task<SlotValidationResult> ValidateSlotForBookingAsync(
        int doctorId,
        DateOnly date,
        TimeSpan startTime,
        TimeSpan endTime,
        int? excludeAppointmentId = null,
        bool requireScheduleGridAlignment = true,
        bool allowInProgressSlot = false,
        CancellationToken ct = default)
    {
        if (endTime <= startTime || startTime < TimeSpan.Zero || endTime > TimeSpan.FromHours(24))
        {
            return SlotValidationResult.Fail(
                "INVALID_TIME_RANGE",
                "وقت البداية والنهاية للموعد غير صالح.",
                StatusCodes.Status400BadRequest);
        }

        var doctor = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Clinic)
            .Include(d => d.Schedules)
            .FirstOrDefaultAsync(d => d.Id == doctorId && d.IsActive && d.Clinic != null && d.Clinic.IsActive, ct);

        if (doctor == null)
        {
            return SlotValidationResult.Fail(
                "DOCTOR_OR_CLINIC_UNAVAILABLE",
                "العيادة أو الطبيب غير متاح حالياً.",
                StatusCodes.Status404NotFound);
        }

        if (_timeProvider.IsPastSlot(date, startTime, endTime, allowInProgress: allowInProgressSlot))
        {
            return SlotValidationResult.Fail(
                "SLOT_IN_THE_PAST",
                "لا يمكن الحجز أو النقل إلى وقت قد انتهى أو في الماضي وفق توقيت الأردن.",
                StatusCodes.Status422UnprocessableEntity);
        }

        var schedule = doctor.Schedules.FirstOrDefault(s => s.DayOfWeek == date.DayOfWeek && s.IsWorkingDay);
        if (schedule == null || schedule.EndTime <= schedule.StartTime)
        {
            return SlotValidationResult.Fail(
                "OUTSIDE_DOCTOR_SCHEDULE",
                "الطبيب لا يعمل في هذا اليوم.",
                StatusCodes.Status409Conflict);
        }

        if (startTime < schedule.StartTime || endTime > schedule.EndTime)
        {
            return SlotValidationResult.Fail(
                "OUTSIDE_WORKING_HOURS",
                "الوقت المطلوب يقع خارج ساعات دوام الطبيب المعتمدة.",
                StatusCodes.Status409Conflict);
        }

        var hasBreak = schedule.BreakStart.HasValue
            && schedule.BreakEnd.HasValue
            && schedule.BreakEnd.Value > schedule.BreakStart.Value;

        if (hasBreak && IntervalsOverlap(startTime, endTime, schedule.BreakStart!.Value, schedule.BreakEnd!.Value))
        {
            return SlotValidationResult.Fail(
                "SLOT_IN_BREAK",
                "الوقت المطلوب يتعارض مع فترة استراحة الطبيب.",
                StatusCodes.Status409Conflict);
        }

        if (requireScheduleGridAlignment)
        {
            var gridStepMinutes = Math.Clamp(doctor.SlotDurationMinutes, 10, 240);
            var anchor = hasBreak && startTime >= schedule.BreakEnd!.Value
                ? schedule.BreakEnd.Value
                : schedule.StartTime;
            var diffMinutes = (startTime - anchor).TotalMinutes;
            if (diffMinutes < 0 || Math.Abs(diffMinutes % gridStepMinutes) > 0.001)
            {
                return SlotValidationResult.Fail(
                    "INVALID_SLOT_ALIGNMENT",
                    "الوقت المختار لا يطابق جدول الفترات الزمنية المعتمد للطبيب.",
                    StatusCodes.Status400BadRequest);
            }
        }

        var timeOffs = await _db.DoctorTimeOffs
            .AsNoTracking()
            .Where(t => t.DoctorId == doctorId && t.Date == date)
            .ToListAsync(ct);

        if (timeOffs.Any(t => t.StartTime == null || t.EndTime == null) ||
            timeOffs.Any(t =>
                t.StartTime.HasValue && t.EndTime.HasValue &&
                t.EndTime.Value > t.StartTime.Value &&
                IntervalsOverlap(startTime, endTime, t.StartTime.Value, t.EndTime.Value)))
        {
            return SlotValidationResult.Fail(
                "DOCTOR_ON_LEAVE",
                "الطبيب في إجازة أو غير متاح في هذه الفترة.",
                StatusCodes.Status409Conflict);
        }

        var overlapQuery = _db.Appointments
            .Where(a => a.DoctorId == doctorId
                     && a.AppointmentDate == date
                     && a.Status != AppointmentStatus.CancelledByPatient
                     && a.Status != AppointmentStatus.CancelledByClinic
                     && a.Status != AppointmentStatus.RejectedByClinic
                     && a.StartTime < endTime
                     && a.EndTime > startTime);

        if (excludeAppointmentId.HasValue)
            overlapQuery = overlapQuery.Where(a => a.Id != excludeAppointmentId.Value);

        var hasOverlap = await overlapQuery.AnyAsync(ct);
        if (hasOverlap)
        {
            return SlotValidationResult.Fail(
                "SLOT_ALREADY_BOOKED",
                "عذراً، الموعد المختار محجوز مسبقاً أو يتعارض مع حجز آخر.",
                StatusCodes.Status409Conflict);
        }

        return SlotValidationResult.Valid();
    }
}
