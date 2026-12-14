using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;

namespace MawaidiClinics.Api.Services;

public interface IPatientNotificationService
{
    void QueueNotification(
        string patientPhone,
        int? appointmentId,
        string? bookingReference,
        string type,
        string titleAr,
        string titleEn,
        string bodyAr,
        string bodyEn);
}

public class PatientNotificationService : IPatientNotificationService
{
    private readonly AppDbContext _db;
    private readonly IJordanTimeProvider? _timeProvider;

    public PatientNotificationService(AppDbContext db, IJordanTimeProvider? timeProvider = null)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public void QueueNotification(
        string patientPhone,
        int? appointmentId,
        string? bookingReference,
        string type,
        string titleAr,
        string titleEn,
        string bodyAr,
        string bodyEn)
    {
        if (string.IsNullOrWhiteSpace(patientPhone))
            return;

        var normalized = PhoneNormalizer.NormalizeJordanPhone(patientPhone);

        _db.PatientNotifications.Add(new PatientNotification
        {
            PatientPhone = normalized,
            AppointmentId = appointmentId,
            BookingReference = bookingReference,
            Type = type,
            TitleAr = titleAr,
            TitleEn = titleEn,
            BodyAr = bodyAr,
            BodyEn = bodyEn,
            IsRead = false,
            CreatedAt = _timeProvider?.UtcNow ?? DateTime.UtcNow
        });
    }
}
