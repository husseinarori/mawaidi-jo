using System.ComponentModel.DataAnnotations;
using MawaidiClinics.Api.Models;

namespace MawaidiClinics.Api.DTOs;

public record SuperAdminLoginRequest(
    [Required] string Username,
    [Required] string Password
);

public record SuperAdminLoginResponse(
    string Token,
    string Username,
    string Role
);

public record AdminClinicListItemDto(
    int Id,
    string ClinicCode,
    string NameAr,
    string NameEn,
    string BioAr,
    int CityAreaId,
    string GovernorateAr,
    string AreaAr,
    string AddressAr,
    string? GoogleMapsUrl,
    string Phone,
    double Rating,
    bool IsActive,
    bool AutoApproveBookings,
    int MaxPatientsPerHour,
    string? WebhookUrl,
    int DoctorsCount,
    int AppointmentsCount
);

public record CreateSuperAdminClinicRequest(
    [Required] string NameAr,
    string? NameEn,
    string? BioAr,
    [Required] int CityAreaId,
    [Required] string AddressAr,
    string? GoogleMapsUrl,
    [Required] string Phone,
    string? ClinicCode,
    string? InitialPassword,
    bool AutoApproveBookings = false,
    int MaxPatientsPerHour = 4,
    string? WebhookUrl = null
);

public record UpdateSuperAdminClinicRequest(
    [Required] string NameAr,
    string? NameEn,
    string? BioAr,
    [Required] int CityAreaId,
    [Required] string AddressAr,
    string? GoogleMapsUrl,
    [Required] string Phone,
    bool IsActive = true,
    bool AutoApproveBookings = true,
    int MaxPatientsPerHour = 4,
    string? WebhookUrl = null
);

public record ResetClinicCredentialsResponse(
    int ClinicId,
    string ClinicCode,
    string NewPassword
);

public record PatientAdminSummaryDto(
    string PatientPhone,
    string PatientName,
    int TotalAppointments,
    int CompletedCount,
    int CancelledCount,
    int NoShowCount,
    bool IsHighRisk,
    bool IsBlocked,
    string? BlockReason,
    DateOnly? LastAppointmentDate
);

public record BlockPatientRequest(
    [Required] string PatientPhone,
    string? ReasonAr
);

public record AdminAppointmentItemDto(
    int Id,
    string BookingReference,
    int ClinicId,
    string ClinicNameAr,
    int DoctorId,
    string DoctorNameAr,
    string PatientName,
    string PatientPhone,
    DateOnly AppointmentDate,
    string StartTime,
    string EndTime,
    AppointmentStatus Status,
    string StatusLabelAr,
    string? ClinicDecisionNote
);

public record AdminChangeAppointmentStatusRequest(
    [Required] AppointmentStatus NewStatus,
    string? NoteAr
);

public record AdminWebhookLogDto(
    int Id,
    int ClinicId,
    string ClinicNameAr,
    int AppointmentId,
    string BookingReference,
    string EventType,
    int? ResponseStatusCode,
    string? ResponseBody,
    bool IsSuccess,
    int AttemptCount,
    DateTime SentAt
);
