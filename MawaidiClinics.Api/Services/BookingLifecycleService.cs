using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;

namespace MawaidiClinics.Api.Services;

public enum StatusActorRole
{
    Patient,
    ClinicAdmin,
    SuperAdmin,
    ExternalClinic,
    System
}

public interface IBookingLifecycleService
{
    bool IsTerminalStatus(AppointmentStatus status);
    bool CanTransition(AppointmentStatus current, AppointmentStatus target, StatusActorRole actor);
    bool CanReschedule(AppointmentStatus current, StatusActorRole actor);
    bool CanCheckIn(AppointmentStatus current, StatusActorRole actor);
    void RecordTransition(
        Appointment appointment,
        AppointmentStatus newStatus,
        StatusActorRole actor,
        string changedBy,
        string? reason = null,
        string? notes = null,
        string? source = null);
    void RecordInitialBooking(
        Appointment appointment,
        AppointmentStatus initialStatus,
        StatusActorRole actor,
        string changedBy,
        string? reason = null,
        string? notes = null,
        string? source = null);
}

public class BookingLifecycleService : IBookingLifecycleService
{
    private readonly AppDbContext _db;
    private readonly IJordanTimeProvider _timeProvider;

    public BookingLifecycleService(AppDbContext db, IJordanTimeProvider? timeProvider = null)
    {
        _db = db;
        _timeProvider = timeProvider ?? new JordanTimeService();
    }

    public bool IsTerminalStatus(AppointmentStatus status)
        => status is AppointmentStatus.Completed
            or AppointmentStatus.CancelledByPatient
            or AppointmentStatus.CancelledByClinic
            or AppointmentStatus.RejectedByClinic
            or AppointmentStatus.NoShow;

    public bool CanReschedule(AppointmentStatus current, StatusActorRole actor)
    {
        if (IsTerminalStatus(current))
            return false;

        return actor is StatusActorRole.Patient
            or StatusActorRole.ClinicAdmin
            or StatusActorRole.SuperAdmin
            or StatusActorRole.System;
    }

    public bool CanCheckIn(AppointmentStatus current, StatusActorRole actor)
    {
        if (actor is not (StatusActorRole.ClinicAdmin or StatusActorRole.SuperAdmin or StatusActorRole.System))
            return false;

        return current is AppointmentStatus.Confirmed or AppointmentStatus.SyncedWithClinic;
    }

    public bool CanTransition(AppointmentStatus current, AppointmentStatus target, StatusActorRole actor)
    {
        // Reject redundant identical status transitions (prevents duplicate illogical audit entries)
        if (current == target)
            return false;

        if (actor == StatusActorRole.SuperAdmin)
        {
            // Even SuperAdmin cannot silently re-open a completed visit without explicit system correction,
            // or mark Completed from Cancelled/Rejected. Allow valid administrative adjustments.
            if (current == AppointmentStatus.Completed && target != AppointmentStatus.Completed)
                return false;
            return true;
        }

        if (IsTerminalStatus(current))
            return false;

        return actor switch
        {
            StatusActorRole.Patient => current switch
            {
                AppointmentStatus.Pending or AppointmentStatus.Confirmed or AppointmentStatus.SyncedWithClinic
                    => target is AppointmentStatus.CancelledByPatient,
                AppointmentStatus.RescheduleProposed
                    => target is AppointmentStatus.CancelledByPatient or AppointmentStatus.Confirmed,
                _ => false
            },

            StatusActorRole.ClinicAdmin => target switch
            {
                AppointmentStatus.Confirmed => current is AppointmentStatus.Pending or AppointmentStatus.RescheduleProposed,
                AppointmentStatus.RejectedByClinic => current is AppointmentStatus.Pending,
                AppointmentStatus.RescheduleProposed => current is AppointmentStatus.Pending
                    or AppointmentStatus.Confirmed
                    or AppointmentStatus.SyncedWithClinic
                    or AppointmentStatus.RescheduleProposed,
                AppointmentStatus.CancelledByClinic => current is AppointmentStatus.Pending
                    or AppointmentStatus.Confirmed
                    or AppointmentStatus.SyncedWithClinic
                    or AppointmentStatus.RescheduleProposed,
                AppointmentStatus.Completed => current is AppointmentStatus.Confirmed or AppointmentStatus.SyncedWithClinic,
                AppointmentStatus.NoShow => current is AppointmentStatus.Confirmed or AppointmentStatus.SyncedWithClinic,
                AppointmentStatus.SyncedWithClinic => current is AppointmentStatus.Pending or AppointmentStatus.Confirmed,
                _ => false
            },

            StatusActorRole.ExternalClinic => target switch
            {
                AppointmentStatus.Confirmed => current is AppointmentStatus.Pending or AppointmentStatus.RescheduleProposed,
                AppointmentStatus.SyncedWithClinic => current is AppointmentStatus.Pending or AppointmentStatus.Confirmed,
                AppointmentStatus.CancelledByClinic => current is AppointmentStatus.Pending
                    or AppointmentStatus.Confirmed
                    or AppointmentStatus.SyncedWithClinic
                    or AppointmentStatus.RescheduleProposed,
                AppointmentStatus.RejectedByClinic => current is AppointmentStatus.Pending,
                AppointmentStatus.Completed => current is AppointmentStatus.Confirmed or AppointmentStatus.SyncedWithClinic,
                AppointmentStatus.NoShow => current is AppointmentStatus.Confirmed or AppointmentStatus.SyncedWithClinic,
                _ => false
            },

            StatusActorRole.System => true,

            _ => false
        };
    }

    public void RecordInitialBooking(
        Appointment appointment,
        AppointmentStatus initialStatus,
        StatusActorRole actor,
        string changedBy,
        string? reason = null,
        string? notes = null,
        string? source = null)
    {
        var utcNow = _timeProvider.UtcNow;
        appointment.Status = initialStatus;
        if (appointment.CreatedAt == default)
            appointment.CreatedAt = utcNow;
        appointment.UpdatedAt = utcNow;

        AddHistoryEntry(
            appointment,
            previousStatus: initialStatus,
            newStatus: initialStatus,
            actor: actor,
            changedBy: changedBy,
            reason: reason ?? "PatientBooked",
            notes: notes,
            source: source,
            utcNow: utcNow);
    }

    public void RecordTransition(
        Appointment appointment,
        AppointmentStatus newStatus,
        StatusActorRole actor,
        string changedBy,
        string? reason = null,
        string? notes = null,
        string? source = null)
    {
        var utcNow = _timeProvider.UtcNow;
        var prev = appointment.Status;
        appointment.Status = newStatus;
        appointment.UpdatedAt = utcNow;

        AddHistoryEntry(
            appointment,
            previousStatus: prev,
            newStatus: newStatus,
            actor: actor,
            changedBy: changedBy,
            reason: reason,
            notes: notes,
            source: source,
            utcNow: utcNow);
    }

    private void AddHistoryEntry(
        Appointment appointment,
        AppointmentStatus previousStatus,
        AppointmentStatus newStatus,
        StatusActorRole actor,
        string changedBy,
        string? reason,
        string? notes,
        string? source,
        DateTime utcNow)
    {
        var resolvedSource = !string.IsNullOrWhiteSpace(source)
            ? source.Trim()
            : actor switch
            {
                StatusActorRole.Patient => "PatientPortal",
                StatusActorRole.ClinicAdmin => "ClinicPortal",
                StatusActorRole.SuperAdmin => "SuperAdmin",
                StatusActorRole.ExternalClinic => "ExternalClinic",
                _ => "System"
            };

        var entry = new AppointmentStatusHistory
        {
            Appointment = appointment,
            PreviousStatus = previousStatus,
            NewStatus = newStatus,
            ChangedBy = string.IsNullOrWhiteSpace(changedBy) ? actor.ToString() : changedBy.Trim(),
            ChangedAt = utcNow,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            Source = resolvedSource
        };

        _db.AppointmentStatusHistories.Add(entry);
    }
}
