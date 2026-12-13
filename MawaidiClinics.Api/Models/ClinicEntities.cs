using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MawaidiClinics.Api.Models;

public enum AppointmentStatus
{
    Pending = 0,
    Confirmed = 1,
    SyncedWithClinic = 2,
    Completed = 3,
    CancelledByPatient = 4,
    CancelledByClinic = 5,
    NoShow = 6,
    RejectedByClinic = 7,
    RescheduleProposed = 8
}

public enum VisitType
{
    NewVisit = 1,
    FollowUp = 2
}

public class CityArea
{
    public int Id { get; set; }
    [Required, MaxLength(100)]
    public string GovernorateAr { get; set; } = string.Empty;
    [Required, MaxLength(100)]
    public string AreaAr { get; set; } = string.Empty;
    public ICollection<Clinic> Clinics { get; set; } = new List<Clinic>();
}

public class Specialty
{
    public int Id { get; set; }
    [Required, MaxLength(120)]
    public string NameAr { get; set; } = string.Empty;
    [Required, MaxLength(120)]
    public string NameEn { get; set; } = string.Empty;
    [MaxLength(60)]
    public string IconName { get; set; } = "medical_services";
    public ICollection<Doctor> Doctors { get; set; } = new List<Doctor>();
}

public class Clinic
{
    public int Id { get; set; }
    [Required, MaxLength(50)]
    public string ClinicCode { get; set; } = string.Empty;
    [Required, MaxLength(200)]
    public string PasswordHash { get; set; } = string.Empty;
    public bool AutoApproveBookings { get; set; } = true;
    public int MaxPatientsPerHour { get; set; } = 4;

    [Required, MaxLength(200)]
    public string NameAr { get; set; } = string.Empty;
    [MaxLength(200)]
    public string NameEn { get; set; } = string.Empty;
    [MaxLength(1000)]
    public string BioAr { get; set; } = string.Empty;
    public int CityAreaId { get; set; }
    public CityArea? CityArea { get; set; }
    [Required, MaxLength(300)]
    public string AddressAr { get; set; } = string.Empty;
    [MaxLength(500)]
    public string? GoogleMapsUrl { get; set; }
    [Required, MaxLength(30)]
    public string Phone { get; set; } = string.Empty;
    public double Rating { get; set; } = 4.8;
    public bool IsActive { get; set; } = true;

    [Required, MaxLength(120)]
    public string ApiKey { get; set; } = string.Empty;
    [MaxLength(64)]
    public string? ApiKeyHash { get; set; }
    [MaxLength(500)]
    public string? WebhookUrl { get; set; }
    [Required, MaxLength(128)]
    public string WebhookSecret { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Doctor> Doctors { get; set; } = new List<Doctor>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
    public ICollection<WebhookDeliveryLog> WebhookLogs { get; set; } = new List<WebhookDeliveryLog>();
}
public class Doctor
{
    public int Id { get; set; }
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    public int SpecialtyId { get; set; }
    public Specialty? Specialty { get; set; }
    [Required, MaxLength(150)]
    public string FullNameAr { get; set; } = string.Empty;
    [MaxLength(150)]
    public string TitleAr { get; set; } = string.Empty;
    [Column(TypeName = "decimal(10,2)")]
    public decimal ConsultationFeeJod { get; set; }
    public int SlotDurationMinutes { get; set; } = 30;
    [MaxLength(100)]
    public string? ExternalClinicDoctorId { get; set; }
    [MaxLength(1000)]
    public string? BioAr { get; set; }
    public int? ExperienceYears { get; set; }
    [MaxLength(500)]
    public string? PhotoUrl { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<DoctorSchedule> Schedules { get; set; } = new List<DoctorSchedule>();
    public ICollection<DoctorTimeOff> TimeOffs { get; set; } = new List<DoctorTimeOff>();
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}

public class DoctorSchedule
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public TimeSpan? BreakStart { get; set; }
    public TimeSpan? BreakEnd { get; set; }
    public bool IsWorkingDay { get; set; } = true;
}

public class DoctorTimeOff
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public DateOnly Date { get; set; }
    public TimeSpan? StartTime { get; set; }
    public TimeSpan? EndTime { get; set; }
    [MaxLength(250)]
    public string? ReasonAr { get; set; }
}

public class Appointment
{
    public int Id { get; set; }
    [Required, MaxLength(40)]
    public string BookingReference { get; set; } = string.Empty;
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    public int DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public int? PatientAccountId { get; set; }
    public PatientAccount? PatientAccount { get; set; }
    [Required, MaxLength(150)]
    public string PatientName { get; set; } = string.Empty;
    [Required, MaxLength(20)]
    public string PatientPhone { get; set; } = string.Empty;
    public VisitType VisitType { get; set; } = VisitType.NewVisit;
    [MaxLength(500)]
    public string? PatientNotes { get; set; }
    [MaxLength(400)]
    public string? ClinicDecisionNote { get; set; }
    public DateOnly? ProposedDate { get; set; }
    public TimeSpan? ProposedStartTime { get; set; }
    public DateOnly AppointmentDate { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Confirmed;
    [MaxLength(100)]
    public string? ExternalClinicAppointmentId { get; set; }
    [MaxLength(100)]
    public string? IdempotencyKey { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

public class BlockedPatient
{
    public int Id { get; set; }
    public int? ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    [Required, MaxLength(20)]
    public string PatientPhone { get; set; } = string.Empty;
    [MaxLength(300)]
    public string? ReasonAr { get; set; }
    public DateTime BlockedAtUtc { get; set; } = DateTime.UtcNow;
}

public class WebhookDeliveryLog
{
    public int Id { get; set; }
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    public int AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }
    [Required, MaxLength(80)]
    public string EventType { get; set; } = string.Empty;
    [Required]
    public string PayloadJson { get; set; } = string.Empty;
    public int? ResponseStatusCode { get; set; }
    [MaxLength(1000)]
    public string? ResponseBody { get; set; }
    public bool IsSuccess { get; set; }
    public int AttemptCount { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

public class AppointmentStatusHistory
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }
    public AppointmentStatus PreviousStatus { get; set; }
    public AppointmentStatus NewStatus { get; set; }
    [Required, MaxLength(120)]
    public string ChangedBy { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(300)]
    public string? Reason { get; set; }
    [MaxLength(600)]
    public string? Notes { get; set; }
    [Required, MaxLength(60)]
    public string Source { get; set; } = "System";
}


public class PatientAccount
{
    public int Id { get; set; }
    [Required, MaxLength(150)]
    public string FullName { get; set; } = string.Empty;
    [Required, MaxLength(20)]
    public string Phone { get; set; } = string.Empty;
    [MaxLength(180)]
    public string? Email { get; set; }
    [Required, MaxLength(200)]
    public string PasswordHash { get; set; } = string.Empty;
    [MaxLength(10)]
    public string PreferredLanguage { get; set; } = "ar";
    public bool NotificationsEnabled { get; set; } = true;
    [MaxLength(300)]
    public string? FcmDeviceToken { get; set; }
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public DateTime? PasswordChangedAtUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public class PatientFavorite
{
    public int Id { get; set; }
    [Required, MaxLength(20)]
    public string PatientPhone { get; set; } = string.Empty;
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class PatientNotification
{
    public int Id { get; set; }
    [Required, MaxLength(20)]
    public string PatientPhone { get; set; } = string.Empty;
    public int? AppointmentId { get; set; }
    [Required, MaxLength(60)]
    public string Type { get; set; } = string.Empty;
    [Required, MaxLength(200)]
    public string TitleAr { get; set; } = string.Empty;
    [Required, MaxLength(200)]
    public string TitleEn { get; set; } = string.Empty;
    [Required, MaxLength(600)]
    public string BodyAr { get; set; } = string.Empty;
    [Required, MaxLength(600)]
    public string BodyEn { get; set; } = string.Empty;
    [MaxLength(40)]
    public string? BookingReference { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ClinicUser
{
    public int Id { get; set; }
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    [Required, MaxLength(150)]
    public string FullName { get; set; } = string.Empty;
    [Required, MaxLength(150)]
    public string UsernameOrEmail { get; set; } = string.Empty;
    [Required, MaxLength(200)]
    public string PasswordHash { get; set; } = string.Empty;
    [Required, MaxLength(30)]
    public string Role { get; set; } = "Receptionist";
    public bool IsActive { get; set; } = true;
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public DateTime? PasswordChangedAtUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ClinicReview
{
    public int Id { get; set; }
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    public int? DoctorId { get; set; }
    public Doctor? Doctor { get; set; }
    public int? PatientAccountId { get; set; }
    [Required, MaxLength(150)]
    public string ReviewerName { get; set; } = string.Empty;
    [Required, MaxLength(20)]
    public string PatientPhone { get; set; } = string.Empty;
    [Range(1, 5)]
    public int Rating { get; set; }
    [MaxLength(1000)]
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public class ClinicTreatment
{
    public int Id { get; set; }
    public int ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    [Required, MaxLength(150)]
    public string NameAr { get; set; } = string.Empty;
    [MaxLength(150)]
    public string? NameEn { get; set; }
    [MaxLength(120)]
    public string? CategoryAr { get; set; }
    [MaxLength(120)]
    public string? CategoryEn { get; set; }
    [MaxLength(600)]
    public string? DescriptionAr { get; set; }
    [MaxLength(600)]
    public string? DescriptionEn { get; set; }
    [Column(TypeName = "decimal(10,2)")]
    public decimal? PriceJod { get; set; }
    public int? DurationMinutes { get; set; }
    public bool IsAvailable { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
