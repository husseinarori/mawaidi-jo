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
    [Required] TimeSpan StartTime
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
    [Required] TimeSpan StartTime
);

public record UpdateClinicSettingsRequest(
    bool AutoApproveBookings,
    string? GoogleMapsUrl,
    string? WebhookUrl
);

public record CancelClinicAppointmentRequest(string? ReasonAr);

public record PortalRescheduleRequest(
    [Required] DateOnly NewDate,
    [Required] TimeSpan NewStartTime,
    string? NoteAr
);
