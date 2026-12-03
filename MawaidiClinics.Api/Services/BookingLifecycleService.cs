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
    bool CanTransition(AppointmentStatus current, AppointmentStatus target, StatusActorRole actor);
    void RecordTransition(
        Appointment appointment,
        AppointmentStatus newStatus,
        StatusActorRole actor,
        string changedBy,
        string? reason = null,
        string? notes = null);
}

public class BookingLifecycleService : IBookingLifecycleService
{
    private readonly AppDbContext _db;

    public BookingLifecycleService(AppDbContext db)
    {
        _db = db;
    }

    public bool CanTransition(AppointmentStatus current, AppointmentStatus target, StatusActorRole actor)
    {
        if (current == target)
            return true;

        var isTerminal = current is AppointmentStatus.Completed
            or AppointmentStatus.CancelledByPatient
            or AppointmentStatus.CancelledByClinic;

        if (actor == StatusActorRole.SuperAdmin)
            return true;

        if (isTerminal)
            return false;

        return actor switch
        {
            StatusActorRole.Patient => target is AppointmentStatus.CancelledByPatient
                or AppointmentStatus.Confirmed
                or AppointmentStatus.Pending,

            StatusActorRole.ClinicAdmin => target is AppointmentStatus.Confirmed
                or AppointmentStatus.RejectedByClinic
                or AppointmentStatus.RescheduleProposed
                or AppointmentStatus.CancelledByClinic
                or AppointmentStatus.Completed
                or AppointmentStatus.NoShow
                or AppointmentStatus.SyncedWithClinic,

            StatusActorRole.ExternalClinic => target is AppointmentStatus.Confirmed
                or AppointmentStatus.SyncedWithClinic
                or AppointmentStatus.Completed
                or AppointmentStatus.CancelledByClinic
                or AppointmentStatus.NoShow
                or AppointmentStatus.RejectedByClinic,

            _ => true
        };
    }

    public void RecordTransition(
        Appointment appointment,
        AppointmentStatus newStatus,
        StatusActorRole actor,
        string changedBy,
        string? reason = null,
        string? notes = null)
    {
        var prev = appointment.Status;
        appointment.Status = newStatus;
        appointment.UpdatedAt = DateTime.UtcNow;

        var entry = new AppointmentStatusHistory
        {
            Appointment = appointment,
            PreviousStatus = prev,
            NewStatus = newStatus,
            ChangedBy = string.IsNullOrWhiteSpace(changedBy) ? actor.ToString() : changedBy.Trim(),
            ChangedAt = DateTime.UtcNow,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        };

        _db.AppointmentStatusHistories.Add(entry);
    }
}