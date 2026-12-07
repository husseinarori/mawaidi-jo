using System.ComponentModel.DataAnnotations;

namespace MawaidiClinics.Api.Models;

public enum OutboxStatus
{
    Pending = 0,
    Processing = 1,
    Processed = 2,
    Failed = 3
}

public static class OutboxEventTypes
{
    public const string AppointmentCreated = "AppointmentCreated";
    public const string AppointmentConfirmed = "AppointmentConfirmed";
    public const string AppointmentRejected = "AppointmentRejected";
    public const string AppointmentRescheduled = "AppointmentRescheduled";
    public const string AppointmentCancelled = "AppointmentCancelled";
    public const string AppointmentCompleted = "AppointmentCompleted";
    public const string AppointmentNoShow = "AppointmentNoShow";
    public const string AppointmentReminder = "AppointmentReminder";
}

/// <summary>
/// Durable Transactional Outbox message stored atomically in the same SQL Server transaction
/// as the core appointment mutation. When Status == Processing, NextRetryAt holds the worker
/// claim lease expiration UTC timestamp for stale crash recovery without redundant columns.
/// </summary>
public class OutboxMessage
{
    public long Id { get; set; }

    [Required, MaxLength(80)]
    public string EventType { get; set; } = string.Empty;

    [Required]
    public string Payload { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ProcessedAt { get; set; }

    public OutboxStatus Status { get; set; } = OutboxStatus.Pending;

    public int RetryCount { get; set; }

    public DateTime? NextRetryAt { get; set; }

    [MaxLength(1000)]
    public string? LastError { get; set; }

    [Required, MaxLength(80)]
    public string CorrelationId { get; set; } = string.Empty;

    [Required, MaxLength(180)]
    public string IdempotencyKey { get; set; } = string.Empty;
}
