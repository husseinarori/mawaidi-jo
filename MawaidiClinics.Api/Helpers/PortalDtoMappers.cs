using MawaidiClinics.Api.Models;

namespace MawaidiClinics.Api.Helpers;

public static class PortalDtoMappers
{
    public static string ResolveIntegrationStatus(Appointment appt, string? webhookUrl)
    {
        if (appt.Status == AppointmentStatus.SyncedWithClinic || !string.IsNullOrWhiteSpace(appt.ExternalClinicAppointmentId))
            return "Synced";

        return string.IsNullOrWhiteSpace(webhookUrl) ? "NotRequired" : "PendingSync";
    }

    public static object MapPortalDoctorDto(Doctor d, DateOnly jordanToday)
    {
        return new
        {
            d.Id,
            d.ClinicId,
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
            d.IsActive,
            schedules = d.Schedules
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
            upcomingLeaves = d.TimeOffs
                .Where(t => t.Date >= jordanToday)
                .OrderBy(t => t.Date)
                .ThenBy(t => t.StartTime)
                .Select(t => new
                {
                    t.Id,
                    date = t.Date,
                    startTime = t.StartTime?.ToString(@"hh\:mm"),
                    endTime = t.EndTime?.ToString(@"hh\:mm"),
                    t.ReasonAr
                })
        };
    }
}
