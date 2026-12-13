using System.Data;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MawaidiClinics.Api.Services;

public record BookingOperationResult<T>(
    bool Success,
    int HttpStatusCode,
    string? ErrorCode,
    string? ErrorMessageAr,
    T? Data)
{
    public static BookingOperationResult<T> Ok(T data, int statusCode = StatusCodes.Status200OK)
        => new(true, statusCode, null, null, data);

    public static BookingOperationResult<T> Fail(int statusCode, string errorCode, string errorMessageAr)
        => new(false, statusCode, errorCode, errorMessageAr, default);
}

public interface IBookingTransactionService
{
    Task<BookingOperationResult<AppointmentResponseDto>> CreatePatientBookingAsync(
        CreateAppointmentRequest request,
        CancellationToken ct = default,
        string? idempotencyKey = null,
        int? patientAccountId = null,
        bool isAuthenticatedPatient = false);

    Task<BookingOperationResult<Appointment>> CreateManualClinicBookingAsync(
        int clinicId,
        string actingUserLabel,
        ManualAppointmentRequest request,
        CancellationToken ct = default);

    Task<BookingOperationResult<AppointmentResponseDto>> RescheduleByPatientAsync(
        string bookingReference,
        RescheduleAppointmentRequest request,
        CancellationToken ct = default);

    Task<BookingOperationResult<Appointment>> RescheduleByClinicAsync(
        int clinicId,
        int appointmentId,
        string actingUserLabel,
        PortalRescheduleRequest request,
        CancellationToken ct = default);

    Task<BookingOperationResult<Appointment>> TransitionStatusAsync(
        int? appointmentId,
        string? bookingReference,
        int? scopedClinicId,
        AppointmentStatus targetStatus,
        StatusActorRole actorRole,
        string changedBy,
        string source,
        string reason,
        string? notes = null,
        string? clinicDecisionNote = null,
        string? externalClinicAppointmentId = null,
        DateOnly? proposedDate = null,
        TimeSpan? proposedStartTime = null,
        string? webhookEventType = null,
        (string Type, string TitleAr, string TitleEn, string BodyAr, string BodyEn)? patientNotification = null,
        CancellationToken ct = default);

    Task<BookingOperationResult<Appointment>> CheckInAsync(
        int clinicId,
        int appointmentId,
        string actingUserLabel,
        CancellationToken ct = default);
}

public class BookingTransactionService : IBookingTransactionService
{
    private readonly AppDbContext _db;
    private readonly ISlotEngineService _slotEngine;
    private readonly IBookingLifecycleService _lifecycle;
    private readonly IPatientNotificationService _notifications;
    private readonly IWebhookQueue _webhookQueue;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IAuditLogService? _audit;
    private readonly IOutboxService? _outbox;

    public BookingTransactionService(
        AppDbContext db,
        ISlotEngineService slotEngine,
        IBookingLifecycleService lifecycle,
        IPatientNotificationService notifications,
        IWebhookQueue webhookQueue,
        IJordanTimeProvider? timeProvider = null,
        IAuditLogService? audit = null,
        IOutboxService? outbox = null)
    {
        _db = db;
        _slotEngine = slotEngine;
        _lifecycle = lifecycle;
        _notifications = notifications;
        _webhookQueue = webhookQueue;
        _timeProvider = timeProvider ?? new JordanTimeService();
        _audit = audit;
        _outbox = outbox;
    }

    private sealed record CreatedBookingPayload(
        Appointment Appt,
        string ClinicName,
        string? MapsUrl,
        string DoctorName,
        string SpecialtyName);

    public async Task<BookingOperationResult<AppointmentResponseDto>> CreatePatientBookingAsync(
        CreateAppointmentRequest request,
        CancellationToken ct = default,
        string? idempotencyKey = null,
        int? patientAccountId = null,
        bool isAuthenticatedPatient = false)
    {
        var normalizedPhone = PhoneNormalizer.NormalizeJordanPhone(request.PatientPhone);
        if (!System.Text.RegularExpressions.Regex.IsMatch(normalizedPhone, @"^07[789]\d{7}$"))
        {
            return BookingOperationResult<AppointmentResponseDto>.Fail(
                StatusCodes.Status400BadRequest,
                "INVALID_PHONE",
                "رقم الهاتف الأردني غير صالح (يجب أن يبدأ بـ 077 أو 078 أو 079)");
        }

        var cleanIdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey)
            ? null
            : idempotencyKey.Trim();
        if (cleanIdempotencyKey != null && cleanIdempotencyKey.Length > 100)
            cleanIdempotencyKey = cleanIdempotencyKey[..100];

        var cleanPatientName = (request.PatientName ?? string.Empty).Trim();

        if (cleanIdempotencyKey != null)
        {
            var existingByKey = await _db.Appointments
                .AsNoTracking()
                .Include(a => a.Clinic)
                .Include(a => a.Doctor)
                    .ThenInclude(d => d!.Specialty)
                .FirstOrDefaultAsync(a =>
                    a.ClinicId == request.ClinicId &&
                    a.PatientPhone == normalizedPhone &&
                    a.IdempotencyKey == cleanIdempotencyKey, ct);
            if (existingByKey != null)
            {
                if (existingByKey.DoctorId != request.DoctorId ||
                    existingByKey.AppointmentDate != request.AppointmentDate ||
                    existingByKey.StartTime != request.StartTime ||
                    !string.Equals(existingByKey.PatientName.Trim(), cleanPatientName, StringComparison.OrdinalIgnoreCase) ||
                    (existingByKey.PatientAccountId.HasValue && patientAccountId != existingByKey.PatientAccountId))
                {
                    return BookingOperationResult<AppointmentResponseDto>.Fail(
                        StatusCodes.Status409Conflict,
                        "IDEMPOTENCY_KEY_CONFLICT",
                        "مفتاح التكرار مستخدم مسبقاً ببيانات حجز مختلفة");
                }

                var replayDto = ToAppointmentDto(
                    existingByKey,
                    existingByKey.Clinic?.NameAr ?? "",
                    existingByKey.Clinic?.GoogleMapsUrl,
                    existingByKey.Doctor?.FullNameAr ?? "",
                    existingByKey.Doctor?.Specialty?.NameAr ?? "");
                if (!isAuthenticatedPatient)
                {
                    replayDto = replayDto with { PatientNotes = null, ClinicDecisionNote = null };
                }
                return BookingOperationResult<AppointmentResponseDto>.Ok(replayDto, StatusCodes.Status200OK);
            }
        }
        var isBlocked = await _db.BlockedPatients
            .AsNoTracking()
            .IgnoreQueryFilters()
            .AnyAsync(b => b.PatientPhone == normalizedPhone && (b.ClinicId == null || b.ClinicId == request.ClinicId), ct);
        if (isBlocked)
        {
            return BookingOperationResult<AppointmentResponseDto>.Fail(
                StatusCodes.Status400BadRequest,
                "PATIENT_PHONE_BLOCKED",
                "رقم الهاتف محظور من إنشاء حجوزات جديدة");
        }

        // Prevent active slot exhaustion per phone per clinic (10 active future bookings cap)
        var today = _timeProvider.JordanToday;
        var activeBookingsCount = await _db.Appointments
            .AsNoTracking()
            .CountAsync(a =>
                a.ClinicId == request.ClinicId &&
                a.PatientPhone == normalizedPhone &&
                a.AppointmentDate >= today &&
                a.Status != AppointmentStatus.CancelledByPatient &&
                a.Status != AppointmentStatus.CancelledByClinic &&
                a.Status != AppointmentStatus.RejectedByClinic &&
                a.Status != AppointmentStatus.Completed &&
                a.Status != AppointmentStatus.NoShow, ct);
        if (activeBookingsCount >= 10)
        {
            return BookingOperationResult<AppointmentResponseDto>.Fail(
                StatusCodes.Status429TooManyRequests,
                "ACTIVE_BOOKING_LIMIT_REACHED",
                "تم بلوغ الحد الأقصى للحجوزات النشطة في هذه العيادة");
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        var txResult = await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            var doctor = await _db.Doctors
                .Include(d => d.Clinic)
                .Include(d => d.Specialty)
                .FirstOrDefaultAsync(d => d.Id == request.DoctorId && d.ClinicId == request.ClinicId && d.IsActive, ct);

            if (doctor == null || doctor.Clinic == null || !doctor.Clinic.IsActive)
            {
                return BookingOperationResult<CreatedBookingPayload>.Fail(
                    StatusCodes.Status404NotFound,
                    "DOCTOR_OR_CLINIC_UNAVAILABLE",
                    "العيادة أو الطبيب غير متاح");
            }

            // Always derive appointment duration strictly on the server (ignore client DurationMinutes tampering)
            var durationMinutes = doctor.SlotDurationMinutes;
            if (request.TreatmentId.HasValue)
            {
                var treatment = await _db.ClinicTreatments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == request.TreatmentId.Value && t.ClinicId == doctor.ClinicId && t.IsAvailable, ct);
                if (treatment == null)
                {
                    return BookingOperationResult<CreatedBookingPayload>.Fail(
                        StatusCodes.Status404NotFound,
                        "TREATMENT_UNAVAILABLE",
                        "الخدمة أو العلاج المطلوب غير متاح في هذه العيادة");
                }
                durationMinutes = treatment.DurationMinutes ?? doctor.SlotDurationMinutes;
            }

            var slotDuration = TimeSpan.FromMinutes(Math.Clamp(durationMinutes, 10, 240));
            var endTime = request.StartTime + slotDuration;

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            // Deterministic lock ordering: Clinic-Date first, then Doctor-Date
            await AcquireBookingLocksAsync(doctor.ClinicId, doctor.Id, request.AppointmentDate, null, ct);

            if (cleanIdempotencyKey != null)
            {
                var raceExisting = await _db.Appointments
                    .Include(a => a.Doctor)
                        .ThenInclude(d => d!.Specialty)
                    .FirstOrDefaultAsync(a =>
                        a.ClinicId == doctor.ClinicId &&
                        a.PatientPhone == normalizedPhone &&
                        a.IdempotencyKey == cleanIdempotencyKey, ct);
                if (raceExisting != null)
                {
                    await tx.RollbackAsync(ct);
                    if (raceExisting.DoctorId != request.DoctorId ||
                        raceExisting.AppointmentDate != request.AppointmentDate ||
                        raceExisting.StartTime != request.StartTime ||
                        !string.Equals(raceExisting.PatientName.Trim(), cleanPatientName, StringComparison.OrdinalIgnoreCase) ||
                        (raceExisting.PatientAccountId.HasValue && patientAccountId != raceExisting.PatientAccountId))
                    {
                        return BookingOperationResult<CreatedBookingPayload>.Fail(
                            StatusCodes.Status409Conflict,
                            "IDEMPOTENCY_KEY_CONFLICT",
                            "مفتاح التكرار مستخدم مسبقاً ببيانات حجز مختلفة");
                    }

                    return BookingOperationResult<CreatedBookingPayload>.Ok(
                        new CreatedBookingPayload(
                            raceExisting,
                            doctor.Clinic.NameAr,
                            doctor.Clinic.GoogleMapsUrl,
                            raceExisting.Doctor?.FullNameAr ?? doctor.FullNameAr,
                            raceExisting.Doctor?.Specialty?.NameAr ?? doctor.Specialty?.NameAr ?? ""),
                        StatusCodes.Status200OK);
                }
            }

            var slotCheck = await _slotEngine.ValidateSlotForBookingAsync(
                doctor.Id,
                request.AppointmentDate,
                request.StartTime,
                endTime,
                excludeAppointmentId: null,
                requireScheduleGridAlignment: true,
                allowInProgressSlot: false,
                ct: ct);

            if (!slotCheck.IsValid)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<CreatedBookingPayload>.Fail(
                    slotCheck.HttpStatusCode,
                    slotCheck.ErrorCode ?? "SLOT_UNAVAILABLE",
                    slotCheck.ErrorMessageAr ?? "عذراً، الموعد المختار غير متاح أو تم حجزه للتو.");
            }

            var duplicateSamePatient = await _db.Appointments.AnyAsync(a =>
                a.DoctorId == doctor.Id &&
                a.AppointmentDate == request.AppointmentDate &&
                a.StartTime < endTime &&
                a.EndTime > request.StartTime &&
                a.PatientPhone == normalizedPhone &&
                a.Status != AppointmentStatus.CancelledByPatient &&
                a.Status != AppointmentStatus.CancelledByClinic &&
                a.Status != AppointmentStatus.RejectedByClinic, ct);

            if (duplicateSamePatient)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<CreatedBookingPayload>.Fail(
                    StatusCodes.Status409Conflict,
                    "DUPLICATE_PATIENT_BOOKING",
                    "يوجد لديك حجز فعال مسبقاً في هذا الموعد");
            }

            if (await ExceedsHourlyCapacityAsync(doctor.Clinic, doctor.ClinicId, request.AppointmentDate, request.StartTime, null, ct))
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<CreatedBookingPayload>.Fail(
                    StatusCodes.Status409Conflict,
                    "CLINIC_HOURLY_CAPACITY_EXCEEDED",
                    "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة لهذه العيادة");
            }

            var utcNow = _timeProvider.UtcNow;
            var initialStatus = doctor.Clinic.AutoApproveBookings
                ? AppointmentStatus.Confirmed
                : AppointmentStatus.Pending;

            var appointment = new Appointment
            {
                BookingReference = await GenerateUniqueBookingReferenceAsync(utcNow, ct),
                ClinicId = doctor.ClinicId,
                DoctorId = doctor.Id,
                PatientAccountId = patientAccountId,
                PatientName = cleanPatientName,
                PatientPhone = normalizedPhone,
                VisitType = request.VisitType == 0 ? VisitType.NewVisit : request.VisitType,
                PatientNotes = string.IsNullOrWhiteSpace(request.PatientNotes) ? null : request.PatientNotes.Trim(),
                AppointmentDate = request.AppointmentDate,
                StartTime = request.StartTime,
                EndTime = endTime,
                Status = initialStatus,
                IdempotencyKey = cleanIdempotencyKey,
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            };

            _db.Appointments.Add(appointment);
            _lifecycle.RecordInitialBooking(
                appointment,
                initialStatus,
                StatusActorRole.Patient,
                $"Patient:{normalizedPhone}",
                "PatientBooked",
                appointment.PatientNotes,
                "PatientPortal");

            await _db.SaveChangesAsync(ct);

            _notifications.QueueNotification(
                normalizedPhone,
                appointment.Id,
                appointment.BookingReference,
                initialStatus == AppointmentStatus.Confirmed ? "BookingConfirmed" : "BookingCreated",
                initialStatus == AppointmentStatus.Confirmed ? "تم تأكيد حجزك" : "تم استلام طلب الحجز",
                initialStatus == AppointmentStatus.Confirmed ? "Booking Confirmed" : "Booking Request Received",
                $"موعدك لدى {doctor.Clinic.NameAr} مع {doctor.FullNameAr} بتاريخ {appointment.AppointmentDate:yyyy-MM-dd} الساعة {appointment.StartTime:hh\\:mm}",
                $"Your booking at {doctor.Clinic.NameEn} on {appointment.AppointmentDate:yyyy-MM-dd} at {appointment.StartTime:hh\\:mm}");

            _outbox?.QueueAppointmentEvent(
                OutboxEventTypes.AppointmentCreated,
                appointment,
                webhookEventType: "appointment.created",
                correlationId: cleanIdempotencyKey ?? appointment.BookingReference,
                idempotencyKey: $"booking:{appointment.Id}:created");

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return BookingOperationResult<CreatedBookingPayload>.Ok(
                new CreatedBookingPayload(
                    appointment,
                    doctor.Clinic.NameAr,
                    doctor.Clinic.GoogleMapsUrl,
                    doctor.FullNameAr,
                    doctor.Specialty?.NameAr ?? ""),
                StatusCodes.Status201Created);
        });

        if (!txResult.Success || txResult.Data == null)
        {
            return BookingOperationResult<AppointmentResponseDto>.Fail(
                txResult.HttpStatusCode,
                txResult.ErrorCode!,
                txResult.ErrorMessageAr!);
        }

        var d = txResult.Data;
        if (txResult.HttpStatusCode == StatusCodes.Status200OK)
        {
            return BookingOperationResult<AppointmentResponseDto>.Ok(
                ToAppointmentDto(d.Appt, d.ClinicName, d.MapsUrl, d.DoctorName, d.SpecialtyName),
                StatusCodes.Status200OK);
        }

        await _webhookQueue.EnqueueAsync(new WebhookJob(d.Appt.Id, "appointment.created"), ct);
        if (_audit != null)
        {
            await _audit.LogAsync(
                SecurityActorTypes.Patient,
                normalizedPhone,
                d.Appt.ClinicId,
                "AppointmentBooked",
                "Appointment",
                d.Appt.Id.ToString(),
                "Success",
                new { bookingReference = d.Appt.BookingReference, doctorId = d.Appt.DoctorId },
                ct);
        }

        return BookingOperationResult<AppointmentResponseDto>.Ok(
            ToAppointmentDto(d.Appt, d.ClinicName, d.MapsUrl, d.DoctorName, d.SpecialtyName),
            StatusCodes.Status201Created);
    }

    public async Task<BookingOperationResult<Appointment>> CreateManualClinicBookingAsync(
        int clinicId,
        string actingUserLabel,
        ManualAppointmentRequest request,
        CancellationToken ct = default)
    {
        var normalizedPhone = PhoneNormalizer.NormalizeJordanPhone(request.PatientPhone);
        if (!System.Text.RegularExpressions.Regex.IsMatch(normalizedPhone, @"^07[789]\d{7}$"))
        {
            return BookingOperationResult<Appointment>.Fail(
                StatusCodes.Status400BadRequest,
                "INVALID_PHONE",
                "رقم الهاتف الأردني غير صالح (يجب أن يبدأ بـ 077 أو 078 أو 079)");
        }
        var isBlocked = await _db.BlockedPatients
            .AsNoTracking()
            .IgnoreQueryFilters()
            .AnyAsync(b => b.PatientPhone == normalizedPhone && (b.ClinicId == null || b.ClinicId == clinicId), ct);
        if (isBlocked)
        {
            return BookingOperationResult<Appointment>.Fail(
                StatusCodes.Status400BadRequest,
                "PATIENT_PHONE_BLOCKED",
                "رقم الهاتف محظور من تسجيل حجوزات");
        }

        if (request.DurationMinutes.HasValue && (request.DurationMinutes.Value < 10 || request.DurationMinutes.Value > 240))
        {
            return BookingOperationResult<Appointment>.Fail(
                StatusCodes.Status400BadRequest,
                "INVALID_DURATION",
                "مدة الموعد يجب أن تكون بين 10 و240 دقيقة");
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        var txResult = await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            var doctor = await _db.Doctors
                .Include(d => d.Clinic)
                .FirstOrDefaultAsync(d => d.Id == request.DoctorId && d.ClinicId == clinicId && d.IsActive, ct);
            if (doctor == null || doctor.Clinic == null || !doctor.Clinic.IsActive)
            {
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status404NotFound,
                    "DOCTOR_NOT_IN_CLINIC",
                    "الطبيب غير تابع لهذه العيادة أو غير نشط");
            }

            var durationMinutes = doctor.SlotDurationMinutes;
            if (request.TreatmentId.HasValue)
            {
                var treatment = await _db.ClinicTreatments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == request.TreatmentId.Value && t.ClinicId == clinicId && t.IsAvailable, ct);
                if (treatment == null)
                {
                    return BookingOperationResult<Appointment>.Fail(
                        StatusCodes.Status404NotFound,
                        "TREATMENT_UNAVAILABLE",
                        "الخدمة المطلوبة غير متاحة في هذه العيادة");
                }
                durationMinutes = treatment.DurationMinutes ?? request.DurationMinutes ?? doctor.SlotDurationMinutes;
            }
            else if (request.DurationMinutes.HasValue)
            {
                durationMinutes = request.DurationMinutes.Value;
            }

            var duration = TimeSpan.FromMinutes(Math.Clamp(durationMinutes, 10, 240));
            var endTime = request.StartTime + duration;

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await AcquireBookingLocksAsync(clinicId, doctor.Id, request.AppointmentDate, null, ct);

            var slotCheck = await _slotEngine.ValidateSlotForBookingAsync(
                doctor.Id,
                request.AppointmentDate,
                request.StartTime,
                endTime,
                excludeAppointmentId: null,
                requireScheduleGridAlignment: false,
                allowInProgressSlot: true,
                ct: ct);

            if (!slotCheck.IsValid)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    slotCheck.HttpStatusCode,
                    slotCheck.ErrorCode ?? "SLOT_UNAVAILABLE",
                    slotCheck.ErrorMessageAr ?? "هذا الوقت غير متاح أو متعارض مع موعد آخر");
            }

            if (await ExceedsHourlyCapacityAsync(doctor.Clinic, clinicId, request.AppointmentDate, request.StartTime, null, ct))
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status409Conflict,
                    "CLINIC_HOURLY_CAPACITY_EXCEEDED",
                    "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة للعيادة");
            }

            var utcNow = _timeProvider.UtcNow;
            var appt = new Appointment
            {
                BookingReference = await GenerateUniqueBookingReferenceAsync(utcNow, ct),
                ClinicId = clinicId,
                DoctorId = doctor.Id,
                PatientName = request.PatientName.Trim(),
                PatientPhone = normalizedPhone,
                VisitType = request.VisitType == 0 ? VisitType.NewVisit : request.VisitType,
                PatientNotes = string.IsNullOrWhiteSpace(request.PatientNotes) ? null : request.PatientNotes.Trim(),
                AppointmentDate = request.AppointmentDate,
                StartTime = request.StartTime,
                EndTime = endTime,
                Status = AppointmentStatus.Confirmed,
                CreatedAt = utcNow,
                UpdatedAt = utcNow
            };

            _db.Appointments.Add(appt);
            _lifecycle.RecordInitialBooking(
                appt,
                AppointmentStatus.Confirmed,
                StatusActorRole.ClinicAdmin,
                actingUserLabel,
                "ManualClinicBooking",
                appt.PatientNotes,
                "ClinicPortal");

            await _db.SaveChangesAsync(ct);

            _outbox?.QueueAppointmentEvent(
                OutboxEventTypes.AppointmentCreated,
                appt,
                webhookEventType: "appointment.created",
                correlationId: appt.BookingReference,
                idempotencyKey: $"booking:{appt.Id}:created");

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return BookingOperationResult<Appointment>.Ok(appt, StatusCodes.Status201Created);
        });

        return txResult;
    }

    public async Task<BookingOperationResult<AppointmentResponseDto>> RescheduleByPatientAsync(
        string bookingReference,
        RescheduleAppointmentRequest request,
        CancellationToken ct = default)
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        var txResult = await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            var lookup = await _db.Appointments
                .AsNoTracking()
                .Where(a => a.BookingReference == bookingReference)
                .Select(a => new { a.Id, a.ClinicId, a.DoctorId })
                .FirstOrDefaultAsync(ct);

            if (lookup == null)
            {
                return BookingOperationResult<AppointmentResponseDto>.Fail(
                    StatusCodes.Status404NotFound,
                    "APPOINTMENT_NOT_FOUND",
                    "الحجز غير موجود");
            }

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await AcquireBookingLocksAsync(lookup.ClinicId, lookup.DoctorId, request.NewDate, lookup.Id, ct);

            var appt = await _db.Appointments
                .Include(a => a.Clinic)
                .Include(a => a.Doctor)
                    .ThenInclude(d => d!.Specialty)
                .FirstOrDefaultAsync(a => a.Id == lookup.Id, ct);

            if (appt == null)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<AppointmentResponseDto>.Fail(
                    StatusCodes.Status404NotFound,
                    "APPOINTMENT_NOT_FOUND",
                    "الحجز غير موجود");
            }

            if (!_lifecycle.CanReschedule(appt.Status, StatusActorRole.Patient))
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<AppointmentResponseDto>.Fail(
                    StatusCodes.Status400BadRequest,
                    "RESCHEDULE_NOT_ALLOWED",
                    "لا يمكن إعادة جدولة موعد ملغي أو مرفوض أو مكتمل");
            }

            if (appt.AppointmentDate == request.NewDate && appt.StartTime == request.NewStartTime)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<AppointmentResponseDto>.Fail(
                    StatusCodes.Status400BadRequest,
                    "SAME_SLOT_RESCHEDULE",
                    "الموعد الجديد مطابق للموعد الحالي");
            }

            var duration = appt.EndTime - appt.StartTime;
            if (duration <= TimeSpan.Zero)
                duration = TimeSpan.FromMinutes(Math.Clamp(appt.Doctor?.SlotDurationMinutes ?? 30, 10, 240));
            var newEnd = request.NewStartTime + duration;

            var slotCheck = await _slotEngine.ValidateSlotForBookingAsync(
                appt.DoctorId,
                request.NewDate,
                request.NewStartTime,
                newEnd,
                excludeAppointmentId: appt.Id,
                requireScheduleGridAlignment: true,
                allowInProgressSlot: false,
                ct: ct);

            if (!slotCheck.IsValid)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<AppointmentResponseDto>.Fail(
                    slotCheck.HttpStatusCode,
                    slotCheck.ErrorCode ?? "SLOT_UNAVAILABLE",
                    slotCheck.ErrorMessageAr ?? "الموعد الجديد غير متاح");
            }

            if (await ExceedsHourlyCapacityAsync(appt.Clinic, appt.ClinicId, request.NewDate, request.NewStartTime, appt.Id, ct))
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<AppointmentResponseDto>.Fail(
                    StatusCodes.Status409Conflict,
                    "CLINIC_HOURLY_CAPACITY_EXCEEDED",
                    "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة للعيادة");
            }

            var wasProposedByClinic = appt.Status == AppointmentStatus.RescheduleProposed;
            var acceptedProposedSlot = wasProposedByClinic
                && appt.ProposedDate.HasValue
                && appt.ProposedStartTime.HasValue
                && appt.ProposedDate.Value == request.NewDate
                && appt.ProposedStartTime.Value == request.NewStartTime;

            appt.AppointmentDate = request.NewDate;
            appt.StartTime = request.NewStartTime;
            appt.EndTime = newEnd;
            appt.ProposedDate = null;
            appt.ProposedStartTime = null;
            appt.ClinicDecisionNote = null;

            var targetStatus = acceptedProposedSlot
                ? AppointmentStatus.Confirmed
                : ((appt.Clinic?.AutoApproveBookings ?? true)
                    ? AppointmentStatus.Confirmed
                    : AppointmentStatus.Pending);

            _lifecycle.RecordTransition(
                appt,
                targetStatus,
                StatusActorRole.Patient,
                $"Patient:{appt.PatientPhone}",
                acceptedProposedSlot ? "AcceptClinicProposedSlot" : "PatientReschedule",
                $"New slot: {request.NewDate:yyyy-MM-dd} {request.NewStartTime:hh\\:mm}",
                "PatientPortal");

            _notifications.QueueNotification(
                appt.PatientPhone,
                appt.Id,
                appt.BookingReference,
                "AppointmentRescheduled",
                "تم تعديل موعد الحجز",
                "Appointment Rescheduled",
                $"تم تحديث موعدك إلى {request.NewDate:yyyy-MM-dd} الساعة {request.NewStartTime:hh\\:mm}",
                $"Your appointment has been updated to {request.NewDate:yyyy-MM-dd} at {request.NewStartTime:hh\\:mm}");

            _outbox?.QueueAppointmentEvent(
                OutboxEventTypes.AppointmentRescheduled,
                appt,
                webhookEventType: "appointment.rescheduled",
                correlationId: appt.BookingReference);

            try
            {
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<AppointmentResponseDto>.Fail(
                    StatusCodes.Status409Conflict,
                    "CONCURRENCY_CONFLICT",
                    "تم تعديل حالة الحجز من عملية أخرى للتو، يرجى تحديث الصفحة والمحاولة مجدداً");
            }

            return BookingOperationResult<AppointmentResponseDto>.Ok(
                ToAppointmentDto(
                    appt,
                    appt.Clinic?.NameAr ?? "",
                    appt.Clinic?.GoogleMapsUrl,
                    appt.Doctor?.FullNameAr ?? "",
                    appt.Doctor?.Specialty?.NameAr ?? ""));
        });

        if (txResult.Success && txResult.Data != null)
        {
            await _webhookQueue.EnqueueAsync(new WebhookJob(txResult.Data.Id, "appointment.rescheduled"), ct);
        }

        return txResult;
    }

    public async Task<BookingOperationResult<Appointment>> RescheduleByClinicAsync(
        int clinicId,
        int appointmentId,
        string actingUserLabel,
        PortalRescheduleRequest request,
        CancellationToken ct = default)
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        var txResult = await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            var lookup = await _db.Appointments
                .AsNoTracking()
                .Where(a => a.Id == appointmentId && a.ClinicId == clinicId)
                .Select(a => new { a.Id, a.ClinicId, a.DoctorId })
                .FirstOrDefaultAsync(ct);

            if (lookup == null)
            {
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status404NotFound,
                    "APPOINTMENT_NOT_FOUND",
                    "الموعد غير موجود");
            }

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await AcquireBookingLocksAsync(clinicId, lookup.DoctorId, request.NewDate, appointmentId, ct);

            var appt = await _db.Appointments
                .Include(a => a.Doctor)
                .Include(a => a.Clinic)
                .FirstOrDefaultAsync(a => a.Id == appointmentId && a.ClinicId == clinicId, ct);

            if (appt == null)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status404NotFound,
                    "APPOINTMENT_NOT_FOUND",
                    "الموعد غير موجود");
            }

            if (!_lifecycle.CanReschedule(appt.Status, StatusActorRole.ClinicAdmin))
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status400BadRequest,
                    "RESCHEDULE_NOT_ALLOWED",
                    "لا يمكن تعديل وقت هذا الموعد في حالته الحالية");
            }

            var duration = appt.EndTime - appt.StartTime;
            if (duration <= TimeSpan.Zero)
                duration = TimeSpan.FromMinutes(Math.Clamp(appt.Doctor?.SlotDurationMinutes ?? 30, 10, 240));
            var newEnd = request.NewStartTime + duration;

            var slotCheck = await _slotEngine.ValidateSlotForBookingAsync(
                appt.DoctorId,
                request.NewDate,
                request.NewStartTime,
                newEnd,
                excludeAppointmentId: appt.Id,
                requireScheduleGridAlignment: false,
                allowInProgressSlot: true,
                ct: ct);

            if (!slotCheck.IsValid)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    slotCheck.HttpStatusCode,
                    slotCheck.ErrorCode ?? "SLOT_UNAVAILABLE",
                    slotCheck.ErrorMessageAr ?? "الموعد الجديد غير متاح أو متعارض مع موعد آخر");
            }

            if (await ExceedsHourlyCapacityAsync(appt.Clinic, clinicId, request.NewDate, request.NewStartTime, appt.Id, ct))
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status409Conflict,
                    "CLINIC_HOURLY_CAPACITY_EXCEEDED",
                    "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة للعيادة");
            }

            appt.AppointmentDate = request.NewDate;
            appt.StartTime = request.NewStartTime;
            appt.EndTime = newEnd;
            appt.ProposedDate = null;
            appt.ProposedStartTime = null;
            appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(request.NoteAr)
                ? $"تم تعديل الموعد إلى {request.NewDate:yyyy-MM-dd} {request.NewStartTime:hh\\:mm}"
                : request.NoteAr.Trim();

            _lifecycle.RecordTransition(
                appt,
                AppointmentStatus.Confirmed,
                StatusActorRole.ClinicAdmin,
                actingUserLabel,
                "ClinicReschedule",
                appt.ClinicDecisionNote,
                "ClinicPortal");

            _notifications.QueueNotification(
                appt.PatientPhone, appt.Id, appt.BookingReference, "AppointmentRescheduled",
                "تم تعديل موعدك من العيادة", "Appointment Rescheduled by Clinic",
                $"تم تعديل موعد {appt.BookingReference} إلى {request.NewDate:yyyy-MM-dd} الساعة {request.NewStartTime:hh\\:mm}",
                $"Booking {appt.BookingReference} was rescheduled to {request.NewDate:yyyy-MM-dd} at {request.NewStartTime:hh\\:mm}");

            _outbox?.QueueAppointmentEvent(
                OutboxEventTypes.AppointmentRescheduled,
                appt,
                webhookEventType: "appointment.rescheduled",
                correlationId: appt.BookingReference);

            try
            {
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status409Conflict,
                    "CONCURRENCY_CONFLICT",
                    "تم تعديل حالة الحجز من عملية أخرى للتو، يرجى تحديث الصفحة");
            }

            return BookingOperationResult<Appointment>.Ok(appt);
        });

        if (txResult.Success && txResult.Data != null)
        {
            await _webhookQueue.EnqueueAsync(new WebhookJob(txResult.Data.Id, "appointment.rescheduled"), ct);
        }

        return txResult;
    }

    public async Task<BookingOperationResult<Appointment>> TransitionStatusAsync(
        int? appointmentId,
        string? bookingReference,
        int? scopedClinicId,
        AppointmentStatus targetStatus,
        StatusActorRole actorRole,
        string changedBy,
        string source,
        string reason,
        string? notes = null,
        string? clinicDecisionNote = null,
        string? externalClinicAppointmentId = null,
        DateOnly? proposedDate = null,
        TimeSpan? proposedStartTime = null,
        string? webhookEventType = null,
        (string Type, string TitleAr, string TitleEn, string BodyAr, string BodyEn)? patientNotification = null,
        CancellationToken ct = default)
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        var txResult = await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            var preQuery = _db.Appointments.AsNoTracking().AsQueryable();
            if (appointmentId.HasValue)
                preQuery = preQuery.Where(a => a.Id == appointmentId.Value);
            else if (!string.IsNullOrWhiteSpace(bookingReference))
                preQuery = preQuery.Where(a => a.BookingReference == bookingReference);
            else
                return BookingOperationResult<Appointment>.Fail(StatusCodes.Status400BadRequest, "INVALID_IDENTIFIER", "معرّف الموعد مطلوب");

            if (scopedClinicId.HasValue)
                preQuery = preQuery.Where(a => a.ClinicId == scopedClinicId.Value);

            var lookup = await preQuery
                .Select(a => new { a.Id, a.ClinicId, a.DoctorId, a.AppointmentDate })
                .FirstOrDefaultAsync(ct);

            if (lookup == null)
            {
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status404NotFound,
                    "APPOINTMENT_NOT_FOUND",
                    "الموعد غير موجود");
            }

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            // If reactivating a previously slot-releasing status (e.g., SuperAdmin override), lock doctor day too
            var locksDoctorDay = !SlotEngineService.IsSlotBlockingStatus(targetStatus)
                ? false
                : actorRole == StatusActorRole.SuperAdmin;

            if (locksDoctorDay)
            {
                await AcquireBookingLocksAsync(lookup.ClinicId, lookup.DoctorId, lookup.AppointmentDate, lookup.Id, ct);
            }
            else
            {
                await AcquireSqlServerAppLockAsync($"mawaidi:appt:{lookup.Id}", ct);
            }

            var appt = await _db.Appointments
                .Include(a => a.Clinic)
                .Include(a => a.Doctor)
                    .ThenInclude(d => d!.Specialty)
                .FirstOrDefaultAsync(a => a.Id == lookup.Id, ct);

            if (appt == null)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(StatusCodes.Status404NotFound, "APPOINTMENT_NOT_FOUND", "الموعد غير موجود");
            }

            // Special case: clinic updating its proposed alternative date/time while already in RescheduleProposed
            var isUpdatingProposal = targetStatus == AppointmentStatus.RescheduleProposed
                && appt.Status == AppointmentStatus.RescheduleProposed
                && actorRole == StatusActorRole.ClinicAdmin
                && proposedDate.HasValue
                && proposedStartTime.HasValue
                && (appt.ProposedDate != proposedDate.Value || appt.ProposedStartTime != proposedStartTime.Value);

            if (!isUpdatingProposal && !_lifecycle.CanTransition(appt.Status, targetStatus, actorRole))
            {
                await tx.RollbackAsync(ct);
                var conflict = appt.Status == targetStatus || _lifecycle.IsTerminalStatus(appt.Status);
                return BookingOperationResult<Appointment>.Fail(
                    conflict ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                    "INVALID_STATUS_TRANSITION",
                    appt.Status == targetStatus
                        ? "الموعد موجود في هذه الحالة مسبقاً"
                        : "انتقال حالة الموعد غير مسموح في حالته الحالية");
            }

            // If proposing an alternative slot, validate proposed date/time is not in the past or conflicting
            if (targetStatus == AppointmentStatus.RescheduleProposed && proposedDate.HasValue && proposedStartTime.HasValue)
            {
                var dur = appt.EndTime - appt.StartTime;
                if (dur <= TimeSpan.Zero)
                    dur = TimeSpan.FromMinutes(Math.Clamp(appt.Doctor?.SlotDurationMinutes ?? 30, 10, 240));
                var proposedCheck = await _slotEngine.ValidateSlotForBookingAsync(
                    appt.DoctorId,
                    proposedDate.Value,
                    proposedStartTime.Value,
                    proposedStartTime.Value + dur,
                    excludeAppointmentId: appt.Id,
                    requireScheduleGridAlignment: false,
                    allowInProgressSlot: false,
                    ct: ct);

                if (!proposedCheck.IsValid)
                {
                    await tx.RollbackAsync(ct);
                    return BookingOperationResult<Appointment>.Fail(
                        proposedCheck.HttpStatusCode,
                        proposedCheck.ErrorCode ?? "PROPOSED_SLOT_UNAVAILABLE",
                        proposedCheck.ErrorMessageAr ?? "الموعد البديل المقترح غير متاح");
                }
            }

            // Prevent reactivating a cancelled/rejected slot if another active booking has taken the overlap
            if (!SlotEngineService.IsSlotBlockingStatus(appt.Status) && SlotEngineService.IsSlotBlockingStatus(targetStatus))
            {
                var overlapCheck = await _slotEngine.ValidateSlotForBookingAsync(
                    appt.DoctorId,
                    appt.AppointmentDate,
                    appt.StartTime,
                    appt.EndTime,
                    excludeAppointmentId: appt.Id,
                    requireScheduleGridAlignment: false,
                    allowInProgressSlot: true,
                    ct: ct);

                if (!overlapCheck.IsValid)
                {
                    await tx.RollbackAsync(ct);
                    return BookingOperationResult<Appointment>.Fail(
                        StatusCodes.Status409Conflict,
                        overlapCheck.ErrorCode ?? "SLOT_OCCUPIED",
                        "لا يمكن إعادة تفعيل هذا الحجز لأن الفترة الزمنية أصبحت محجوزة لموعد آخر");
                }
            }

            if (clinicDecisionNote != null)
                appt.ClinicDecisionNote = clinicDecisionNote;
            if (!string.IsNullOrWhiteSpace(externalClinicAppointmentId))
                appt.ExternalClinicAppointmentId = externalClinicAppointmentId.Trim();
            if (proposedDate.HasValue)
                appt.ProposedDate = proposedDate;
            if (proposedStartTime.HasValue)
                appt.ProposedStartTime = proposedStartTime;

            var resolvedChangedBy = (actorRole == StatusActorRole.Patient && changedBy == "Patient")
                ? $"Patient:{appt.PatientPhone}"
                : changedBy;

            _lifecycle.RecordTransition(
                appt,
                targetStatus,
                actorRole,
                resolvedChangedBy,
                reason,
                notes,
                source);

            if (patientNotification.HasValue)
            {
                var n = patientNotification.Value;
                var refStr = appt.BookingReference;
                var dateStr = (proposedDate ?? appt.AppointmentDate).ToString("yyyy-MM-dd");
                var timeStr = (proposedStartTime ?? appt.StartTime).ToString(@"hh\:mm");
                _notifications.QueueNotification(
                    appt.PatientPhone,
                    appt.Id,
                    appt.BookingReference,
                    n.Type,
                    n.TitleAr,
                    n.TitleEn,
                    n.BodyAr.Replace("{ref}", refStr).Replace("{date}", dateStr).Replace("{time}", timeStr),
                    n.BodyEn.Replace("{ref}", refStr).Replace("{date}", dateStr).Replace("{time}", timeStr));
            }

            var outboxEventType = MapStatusToOutboxEventType(targetStatus);
            if (outboxEventType != null)
            {
                _outbox?.QueueAppointmentEvent(
                    outboxEventType,
                    appt,
                    webhookEventType: webhookEventType,
                    correlationId: appt.BookingReference);
            }

            try
            {
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status409Conflict,
                    "CONCURRENCY_CONFLICT",
                    "تم تعديل حالة الموعد من عملية أخرى للتو، يرجى تحديث الصفحة والمحاولة مجدداً");
            }

            return BookingOperationResult<Appointment>.Ok(appt);
        });

        if (txResult.Success && txResult.Data != null && !string.IsNullOrWhiteSpace(webhookEventType))
        {
            await _webhookQueue.EnqueueAsync(new WebhookJob(txResult.Data.Id, webhookEventType), ct);
        }

        return txResult;
    }

    public async Task<BookingOperationResult<Appointment>> CheckInAsync(
        int clinicId,
        int appointmentId,
        string actingUserLabel,
        CancellationToken ct = default)
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await AcquireSqlServerAppLockAsync($"mawaidi:appt:{appointmentId}", ct);

            var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId && a.ClinicId == clinicId, ct);
            if (appt == null)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(StatusCodes.Status404NotFound, "APPOINTMENT_NOT_FOUND", "الموعد غير موجود");
            }

            if (!_lifecycle.CanCheckIn(appt.Status, StatusActorRole.ClinicAdmin))
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status400BadRequest,
                    "CHECKIN_NOT_ALLOWED",
                    "يمكن تسجيل الوصول للمواعيد المؤكدة فقط");
            }

            var alreadyCheckedIn = await _db.AppointmentStatusHistories
                .AnyAsync(h => h.AppointmentId == appt.Id && h.Reason == "PatientCheckedIn", ct);

            if (alreadyCheckedIn)
            {
                await tx.RollbackAsync(ct);
                return BookingOperationResult<Appointment>.Fail(
                    StatusCodes.Status409Conflict,
                    "ALREADY_CHECKED_IN",
                    "تم تسجيل وصول المريض مسبقاً لهذا الموعد");
            }

            _lifecycle.RecordTransition(
                appt,
                appt.Status,
                StatusActorRole.ClinicAdmin,
                actingUserLabel,
                "PatientCheckedIn",
                "تم تسجيل وصول المريض في العيادة",
                "ClinicPortal");

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return BookingOperationResult<Appointment>.Ok(appt);
        });
    }

    private async Task AcquireBookingLocksAsync(
        int clinicId,
        int doctorId,
        DateOnly date,
        int? appointmentId,
        CancellationToken ct)
    {
        // Strict hierarchy: Clinic-Date -> Doctor-Date -> AppointmentId
        await AcquireSqlServerAppLockAsync($"mawaidi:clinic:{clinicId}:date:{date:yyyy-MM-dd}", ct);
        await AcquireSqlServerAppLockAsync($"mawaidi:doctor:{doctorId}:date:{date:yyyy-MM-dd}", ct);
        if (appointmentId.HasValue)
            await AcquireSqlServerAppLockAsync($"mawaidi:appt:{appointmentId.Value}", ct);
    }

    private async Task AcquireSqlServerAppLockAsync(string resource, CancellationToken ct)
    {
        if (!_db.Database.IsSqlServer())
            return;

        var conn = _db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct);

        var currentTx = _db.Database.CurrentTransaction?.GetDbTransaction();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = currentTx;
        cmd.CommandText = "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;";

        var resParam = cmd.CreateParameter();
        resParam.ParameterName = "@result";
        resParam.DbType = DbType.Int32;
        resParam.Direction = ParameterDirection.Output;
        cmd.Parameters.Add(resParam);

        var nameParam = cmd.CreateParameter();
        nameParam.ParameterName = "@resource";
        nameParam.DbType = DbType.String;
        nameParam.Size = 255;
        nameParam.Value = resource;
        cmd.Parameters.Add(nameParam);

        await cmd.ExecuteNonQueryAsync(ct);
        var lockResult = resParam.Value is int i ? i : Convert.ToInt32(resParam.Value);
        if (lockResult < 0)
            throw new TimeoutException($"Unable to acquire booking lock '{resource}' (sp_getapplock={lockResult}).");
    }

    private async Task<bool> ExceedsHourlyCapacityAsync(
        Clinic? clinic,
        int clinicId,
        DateOnly date,
        TimeSpan startTime,
        int? excludeAppointmentId,
        CancellationToken ct)
    {
        if (clinic == null || clinic.MaxPatientsPerHour <= 0)
            return false;

        var hourStart = new TimeSpan(startTime.Hours, 0, 0);
        var hourEnd = hourStart.Add(TimeSpan.FromHours(1));
        var query = _db.Appointments
            .Where(a => a.ClinicId == clinicId
                     && a.AppointmentDate == date
                     && a.StartTime >= hourStart
                     && a.StartTime < hourEnd
                     && a.Status != AppointmentStatus.CancelledByPatient
                     && a.Status != AppointmentStatus.CancelledByClinic
                     && a.Status != AppointmentStatus.RejectedByClinic);

        if (excludeAppointmentId.HasValue)
            query = query.Where(a => a.Id != excludeAppointmentId.Value);

        var countInHour = await query.CountAsync(ct);
        return countInHour >= clinic.MaxPatientsPerHour;
    }

    private async Task<string> GenerateUniqueBookingReferenceAsync(DateTime utcNow, CancellationToken ct)
    {
        var datePart = _timeProvider.ToJordanLocal(utcNow).ToString("yyMMdd");
        for (var i = 0; i < 8; i++)
        {
            var digits = Random.Shared.Next(100000, 999999);
            var candidate = $"MWD-{datePart}-{digits}";
            var exists = await _db.Appointments.AsNoTracking().AnyAsync(a => a.BookingReference == candidate, ct);
            if (!exists)
                return candidate;
        }
        return $"MWD-{datePart}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
    }

    private static string? MapStatusToOutboxEventType(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Confirmed => OutboxEventTypes.AppointmentConfirmed,
        AppointmentStatus.SyncedWithClinic => OutboxEventTypes.AppointmentConfirmed,
        AppointmentStatus.RejectedByClinic => OutboxEventTypes.AppointmentRejected,
        AppointmentStatus.RescheduleProposed => OutboxEventTypes.AppointmentRescheduled,
        AppointmentStatus.CancelledByPatient => OutboxEventTypes.AppointmentCancelled,
        AppointmentStatus.CancelledByClinic => OutboxEventTypes.AppointmentCancelled,
        AppointmentStatus.Completed => OutboxEventTypes.AppointmentCompleted,
        AppointmentStatus.NoShow => OutboxEventTypes.AppointmentNoShow,
        _ => null
    };

    public static AppointmentResponseDto ToAppointmentDto(
        Appointment a,
        string clinicNameAr,
        string? clinicGoogleMapsUrl,
        string doctorNameAr,
        string specialtyNameAr) => new(
        Id: a.Id,
        BookingReference: a.BookingReference,
        ClinicId: a.ClinicId,
        ClinicNameAr: clinicNameAr,
        ClinicGoogleMapsUrl: clinicGoogleMapsUrl,
        DoctorId: a.DoctorId,
        DoctorNameAr: doctorNameAr,
        SpecialtyNameAr: specialtyNameAr,
        PatientName: a.PatientName,
        PatientPhone: a.PatientPhone,
        VisitType: a.VisitType,
        VisitTypeLabelAr: a.VisitType == VisitType.FollowUp ? "مراجعة" : "كشف جديد",
        PatientNotes: a.PatientNotes,
        ClinicDecisionNote: a.ClinicDecisionNote,
        ProposedDate: a.ProposedDate,
        ProposedStartTime: a.ProposedStartTime?.ToString(@"hh\:mm"),
        AppointmentDate: a.AppointmentDate,
        StartTime: a.StartTime.ToString(@"hh\:mm"),
        EndTime: a.EndTime.ToString(@"hh\:mm"),
        Status: a.Status,
        StatusLabelAr: Controllers.PatientBookingController.MapStatusAr(a.Status),
        ExternalClinicAppointmentId: a.ExternalClinicAppointmentId
    );
}
