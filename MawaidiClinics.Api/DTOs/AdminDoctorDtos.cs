using System.ComponentModel.DataAnnotations;

namespace MawaidiClinics.Api.DTOs;

public record AdminCreateDoctorRequest(
    [Required] int ClinicId,
    [Required] int SpecialtyId,
    [Required, MaxLength(150)] string FullNameAr,
    [MaxLength(150)] string? TitleAr,
    decimal ConsultationFeeJod,
    int SlotDurationMinutes,
    string? ExternalClinicDoctorId
);

public record AdminSetDoctorScheduleRequest(
    DayOfWeek DayOfWeek,
    TimeSpan StartTime,
    TimeSpan EndTime,
    TimeSpan? BreakStart,
    TimeSpan? BreakEnd,
    bool IsWorkingDay = true
);

public record AdminAddDoctorTimeOffRequest(
    [Required] DateOnly Date,
    TimeSpan? StartTime,
    TimeSpan? EndTime,
    [MaxLength(250)] string? ReasonAr
);
