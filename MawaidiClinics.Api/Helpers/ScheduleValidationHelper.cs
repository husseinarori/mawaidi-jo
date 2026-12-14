using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;

namespace MawaidiClinics.Api.Helpers;

public static class ScheduleValidationHelper
{
    public static void AddDefaultWeeklySchedules(AppDbContext db, int doctorId)
    {
        foreach (DayOfWeek day in Enum.GetValues<DayOfWeek>())
        {
            var isWork = day != DayOfWeek.Friday && day != DayOfWeek.Saturday;
            db.DoctorSchedules.Add(new DoctorSchedule
            {
                DoctorId = doctorId,
                DayOfWeek = day,
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(17, 0, 0),
                IsWorkingDay = isWork
            });
        }
    }

    public static string? ValidateScheduleWindow(
        bool isWorkingDay,
        TimeSpan startTime,
        TimeSpan endTime,
        TimeSpan? breakStart,
        TimeSpan? breakEnd)
    {
        if (isWorkingDay && startTime >= endTime)
            return "وقت البداية يجب أن يكون قبل وقت النهاية";

        if (breakStart.HasValue && breakEnd.HasValue && breakStart.Value >= breakEnd.Value)
            return "وقت بداية الاستراحة يجب أن يكون قبل نهايتها";

        return null;
    }

    public static string? ValidateLeaveWindow(TimeSpan? startTime, TimeSpan? endTime)
    {
        if (startTime.HasValue && endTime.HasValue && startTime.Value >= endTime.Value)
            return "وقت بداية الإجازة يجب أن يكون قبل نهايتها";

        return null;
    }
}
