using System.ComponentModel.DataAnnotations;

namespace MawaidiClinics.Api.Models;

public enum SessionStatus
{
    Active = 1,
    Revoked = 2,
    Expired = 3,
    Compromised = 4
}

public static class SecurityActorTypes
{
    public const string ClinicUser = "ClinicUser";
    public const string Patient = "Patient";
    public const string SuperAdmin = "SuperAdmin";
    public const string ExternalClinic = "ExternalClinic";
    public const string Anonymous = "Anonymous";
    public const string System = "System";
}

public class SuperAdminAccount
{
    public int Id { get; set; }
    [Required, MaxLength(100)]
    public string Username { get; set; } = string.Empty;
    [Required, MaxLength(150)]
    public string FullName { get; set; } = string.Empty;
    [MaxLength(180)]
    public string? Email { get; set; }
    [Required, MaxLength(200)]
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public bool MfaEnabled { get; set; }
    [MaxLength(256)]
    public string? MfaSecretProtected { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public DateTime? PasswordChangedAtUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuthSession
{
    public Guid Id { get; set; }
    [Required, MaxLength(40)]
    public string ActorType { get; set; } = string.Empty;
    public int ActorId { get; set; }
    public int? ClinicId { get; set; }
    [Required, MaxLength(40)]
    public string Role { get; set; } = string.Empty;
    public Guid TokenFamilyId { get; set; }
    [Required, MaxLength(128)]
    public string CurrentTokenHash { get; set; } = string.Empty;
    [MaxLength(200)]
    public string? DeviceInfo { get; set; }
    [MaxLength(64)]
    public string? IpAddress { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.Active;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime LastUsedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAtUtc { get; set; }
    [MaxLength(200)]
    public string? RevocationReason { get; set; }

    public ICollection<AuthRefreshToken> RefreshTokens { get; set; } = new List<AuthRefreshToken>();
}

public class AuthRefreshToken
{
    public Guid Id { get; set; }
    public Guid SessionId { get; set; }
    public AuthSession? Session { get; set; }
    [Required, MaxLength(128)]
    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? UsedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    [Required, MaxLength(80)]
    public string ActorId { get; set; } = "0";
    [Required, MaxLength(40)]
    public string ActorType { get; set; } = SecurityActorTypes.Anonymous;
    public int? ClinicId { get; set; }
    [Required, MaxLength(100)]
    public string Action { get; set; } = string.Empty;
    [Required, MaxLength(80)]
    public string EntityType { get; set; } = string.Empty;
    [Required, MaxLength(80)]
    public string EntityId { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    [Required, MaxLength(40)]
    public string Result { get; set; } = "Success";
    [Required, MaxLength(80)]
    public string CorrelationId { get; set; } = string.Empty;
    [MaxLength(64)]
    public string? IpAddress { get; set; }
    [MaxLength(1000)]
    public string? DetailsJson { get; set; }
}
