using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;

namespace MawaidiClinics.Api.Helpers;

public static class DomainMappers
{
    public static string MapStatusAr(AppointmentStatus status) => status switch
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

    public static ClinicSummaryDto ToClinicSummaryDto(Clinic c, DateTime? jordanNowOverride = null)
    {
        var jordanNow = jordanNowOverride
            ?? TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, JordanTimeService.ResolveJordanTimeZone());
        var todayDow = jordanNow.DayOfWeek;
        var nowTime = jordanNow.TimeOfDay;

        var isOpen = c.Doctors.Any(d => d.Schedules.Any(s =>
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

    public static AppointmentResponseDto ToAppointmentDto(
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
}
