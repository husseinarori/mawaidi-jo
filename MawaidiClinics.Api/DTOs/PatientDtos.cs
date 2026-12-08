using System.ComponentModel.DataAnnotations;

namespace MawaidiClinics.Api.DTOs;

public record PatientRegisterRequest(
    [Required, MinLength(2), MaxLength(150)] string FullName,
    [Required, MinLength(9), MaxLength(20)] string Phone,
    [EmailAddress, MaxLength(180)] string? Email,
    [Required, MinLength(6), MaxLength(100)] string Password,
    string? PreferredLanguage
);

public record PatientLoginRequest(
    [Required] string Phone,
    [Required] string Password
);

public record PatientUpdateProfileRequest(
    [Required, MinLength(2), MaxLength(150)] string FullName,
    [EmailAddress, MaxLength(180)] string? Email,
    string? PreferredLanguage,
    bool? NotificationsEnabled
);

public record PatientProfileDto(
    int Id,
    string FullName,
    string Phone,
    string? Email,
    string PreferredLanguage,
    bool NotificationsEnabled,
    int UpcomingCount,
    int FavoritesCount,
    int UnreadNotificationsCount
);

public record PatientAuthResponse(
    string Token,
    PatientProfileDto Profile,
    string? RefreshToken = null,
    DateTime? ExpiresAtUtc = null,
    Guid? SessionId = null
);

public record DoctorScheduleDto(
    int DayOfWeek,
    string StartTime,
    string EndTime,
    string? BreakStart,
    string? BreakEnd,
    bool IsWorkingDay
);

public record RegisterDeviceTokenRequest(
    [MaxLength(300)] string? DeviceToken
);

public record DeletePatientAccountRequest(
    [Required, MinLength(6), MaxLength(100)] string CurrentPassword,
    [MaxLength(400)] string? Reason
);
