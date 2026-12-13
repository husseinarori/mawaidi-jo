using System.ComponentModel.DataAnnotations;
using MawaidiClinics.Api.Models;

namespace MawaidiClinics.Api.DTOs;

public record CityAreaDto(int Id, string GovernorateAr, string AreaAr);

public record SpecialtyDto(int Id, string NameAr, string NameEn, string IconName);

public record ClinicSummaryDto(
    int Id,
    string ClinicCode,
    string NameAr,
    string NameEn,
    string BioAr,
    string GovernorateAr,
    string AreaAr,
    string AddressAr,
    string? GoogleMapsUrl,
    string Phone,
    double Rating,
    bool IsOpenNow,
    bool AutoApproveBookings,
    int DoctorsCount
);

public record DoctorDto(
    int Id,
    int ClinicId,
    string ClinicNameAr,
    int SpecialtyId,
    string SpecialtyNameAr,
    string FullNameAr,
    string TitleAr,
    decimal ConsultationFeeJod,
    int SlotDurationMinutes
);

public record TimeSlotDto(string StartTime, string EndTime, bool IsAvailable);

public record CreateAppointmentRequest(
    [Required] int ClinicId,
    [Required] int DoctorId,
    [Required, MinLength(2), MaxLength(150)] string PatientName,
    [Required, MinLength(7), MaxLength(20)] string PatientPhone,
    VisitType VisitType,
    [MaxLength(500)] string? PatientNotes,
    [Required] DateOnly AppointmentDate,
    [Required] TimeSpan StartTime,
    int? TreatmentId = null,
    int? DurationMinutes = null
);

public record RescheduleAppointmentRequest(
    [Required] DateOnly NewDate,
    [Required] TimeSpan NewStartTime
);

public record AppointmentResponseDto(
    int Id,
    string BookingReference,
    int ClinicId,
    string ClinicNameAr,
    string? ClinicGoogleMapsUrl,
    int DoctorId,
    string DoctorNameAr,
    string SpecialtyNameAr,
    string PatientName,
    string PatientPhone,
    VisitType VisitType,
    string VisitTypeLabelAr,
    string? PatientNotes,
    string? ClinicDecisionNote,
    DateOnly? ProposedDate,
    string? ProposedStartTime,
    DateOnly AppointmentDate,
    string StartTime,
    string EndTime,
    AppointmentStatus Status,
    string StatusLabelAr,
    string? ExternalClinicAppointmentId
);

public record ClinicWebhookConfigRequest(string? WebhookUrl);

public record ExternalAppointmentStatusUpdateRequest(
    AppointmentStatus NewStatus,
    string? ExternalClinicAppointmentId
);

public record ClinicLoginRequest(
    [Required] string ClinicCode,
    [Required] string Password
);

public record ClinicLoginResponse(
    string Token,
    int ClinicId,
    string ClinicCode,
    string NameAr,
    bool AutoApproveBookings
);

public record RejectAppointmentRequest(string? ReasonAr);

public record ProposeRescheduleRequest(
    [Required] DateOnly ProposedDate,
    [Required] TimeSpan ProposedStartTime,
    string? NoteAr
);

public record ManualAppointmentRequest(
    [Required] int DoctorId,
    [Required] string PatientName,
    [Required] string PatientPhone,
    VisitType VisitType,
    string? PatientNotes,
    [Required] DateOnly AppointmentDate,
    [Required] TimeSpan StartTime,
    int? TreatmentId = null,
    int? DurationMinutes = null
);

public record UpdateClinicSettingsRequest(
    bool AutoApproveBookings,
    string? GoogleMapsUrl,
    string? WebhookUrl,
    int? MaxPatientsPerHour = null
);

public record CancelClinicAppointmentRequest(string? ReasonAr);

public record PortalRescheduleRequest(
    [Required] DateOnly NewDate,
    [Required] TimeSpan NewStartTime,
    string? NoteAr
);

public record PortalLoginRequest(
    string? UsernameOrEmail,
    string? ClinicCode,
    [Required] string Password
);

public record PortalUpsertDoctorRequest(
    [Required] int SpecialtyId,
    [Required, MinLength(2), MaxLength(150)] string FullNameAr,
    [MaxLength(150)] string? TitleAr,
    decimal ConsultationFeeJod,
    int SlotDurationMinutes,
    [MaxLength(1000)] string? BioAr,
    int? ExperienceYears,
    [MaxLength(500)] string? PhotoUrl,
    bool? IsActive = null
);

public record PortalDoctorStatusRequest(bool? IsActive);

public record PortalDoctorScheduleItemRequest(
    int DayOfWeek,
    TimeSpan StartTime,
    TimeSpan EndTime,
    TimeSpan? BreakStart,
    TimeSpan? BreakEnd,
    bool IsWorkingDay
);

public record PortalUpdateDoctorSchedulesRequest(
    [Required] List<PortalDoctorScheduleItemRequest> Schedules
);

public record PortalAddDoctorLeaveRequest(
    [Required] DateOnly Date,
    TimeSpan? StartTime,
    TimeSpan? EndTime,
    [MaxLength(250)] string? ReasonAr
);

public record PortalCreateStaffRequest(
    [Required, MinLength(2), MaxLength(150)] string FullName,
    [Required, MinLength(3), MaxLength(150)] string UsernameOrEmail,
    [Required, MinLength(6), MaxLength(100)] string Password,
    string? Role
);

public record PortalStaffStatusRequest(bool? IsActive);

public record UpsertReviewRequest(
    [Range(1, 5)] int Rating,
    [MaxLength(1000)] string? Comment,
    int? DoctorId = null
);

public record ClinicReviewDto(
    int Id,
    int ClinicId,
    int? DoctorId,
    string? DoctorNameAr,
    string ReviewerName,
    int Rating,
    string? Comment,
    DateTime CreatedAt,
    bool IsOwnedByCaller = false
);

public record ClinicReviewsSummaryDto(
    double AverageRating,
    int TotalReviews,
    Dictionary<int, int> Distribution,
    List<ClinicReviewDto> Reviews
);

public record PortalUpsertTreatmentRequest(
    [Required, MinLength(2), MaxLength(150)] string NameAr,
    [MaxLength(150)] string? NameEn,
    [MaxLength(120)] string? CategoryAr,
    [MaxLength(120)] string? CategoryEn,
    [MaxLength(600)] string? DescriptionAr,
    [MaxLength(600)] string? DescriptionEn,
    decimal? PriceJod,
    int? DurationMinutes,
    bool IsAvailable = true
);

public record ClinicTreatmentDto(
    int Id,
    int ClinicId,
    string NameAr,
    string? NameEn,
    string? CategoryAr,
    string? CategoryEn,
    string? DescriptionAr,
    string? DescriptionEn,
    decimal? PriceJod,
    int? DurationMinutes,
    bool IsAvailable
);
