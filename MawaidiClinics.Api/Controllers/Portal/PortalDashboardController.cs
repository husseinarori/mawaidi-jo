using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Helpers;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Portal;

public class PortalDashboardController : PortalControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IClinicAuthService _clinicAuth;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;

    public PortalDashboardController(
        AppDbContext db,
        IJordanTimeProvider timeProvider,
        IClinicAuthService clinicAuth,
        ITokenAndSessionService tokens,
        IAuditLogService audit)
    {
        _db = db;
        _timeProvider = timeProvider;
        _clinicAuth = clinicAuth;
        _tokens = tokens;
        _audit = audit;
    }

    [AllowAnonymous]
    [EnableRateLimiting(MawaidiRateLimitPolicies.AuthLogin)]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] PortalLoginRequest req, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var identifier = !string.IsNullOrWhiteSpace(req.UsernameOrEmail) ? req.UsernameOrEmail : req.ClinicCode;
        var result = await _clinicAuth.AuthenticateAsync(identifier, req.Password, ip, ct);
        if (result.User == null || result.Clinic == null)
            return StatusCode(result.StatusCode, new { message = result.ErrorMessage ?? "بيانات الدخول غير صحيحة" });

        var user = result.User;
        var clinic = result.Clinic;
        var issued = await _tokens.CreateClinicSessionAsync(user, clinic, Request.Headers.UserAgent.ToString(), ip, ct);
        await _audit.LogAsync(
            SecurityActorTypes.ClinicUser,
            user.Id.ToString(),
            clinic.Id,
            "ClinicLoginSuccess",
            "AuthSession",
            issued.SessionId.ToString(),
            "Success",
            new { role = user.Role, ipAddress = ip },
            ct);

        return Ok(new
        {
            token = issued.AccessToken,
            refreshToken = issued.RefreshToken,
            sessionId = issued.SessionId,
            expiresAtUtc = issued.AccessExpiresAtUtc,
            refreshExpiresAtUtc = issued.RefreshExpiresAtUtc,
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            nameAr = clinic.NameAr,
            autoApproveBookings = clinic.AutoApproveBookings,
            clinicUserId = user.Id,
            fullName = user.FullName,
            usernameOrEmail = user.UsernameOrEmail,
            role = user.Role
        });
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var jordanToday = _timeProvider.JordanToday;
        var targetDate = date ?? jordanToday;
        var clinic = await _db.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        if (clinic == null) return NotFound();

        static bool IsCancelledOrRejected(AppointmentStatus st) =>
            st == AppointmentStatus.CancelledByPatient ||
            st == AppointmentStatus.CancelledByClinic ||
            st == AppointmentStatus.RejectedByClinic;

        static bool IsConfirmedLike(AppointmentStatus st) =>
            st == AppointmentStatus.Confirmed || st == AppointmentStatus.SyncedWithClinic;

        var scopedQuery = _db.Appointments.AsNoTracking().Where(a => a.ClinicId == clinicId.Value);
        if (date.HasValue)
            scopedQuery = scopedQuery.Where(a => a.AppointmentDate == date.Value);

        var statusCounts = await scopedQuery
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var pendingCount = statusCounts.Where(x => x.Status == AppointmentStatus.Pending).Sum(x => x.Count);
        var confirmedCount = statusCounts.Where(x => IsConfirmedLike(x.Status)).Sum(x => x.Count);
        var completedCount = statusCounts.Where(x => x.Status == AppointmentStatus.Completed).Sum(x => x.Count);
        var cancelledCount = statusCounts.Where(x => IsCancelledOrRejected(x.Status)).Sum(x => x.Count);
        var scopedTotalCount = statusCounts.Sum(x => x.Count);
        var allTimeTotalCount = await _db.Appointments.AsNoTracking().CountAsync(a => a.ClinicId == clinicId.Value, ct);

        var trendStart = jordanToday.AddDays(-7);
        var trendEnd = trendStart.AddDays(13);
        var windowAppts = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.ClinicId == clinicId.Value && a.AppointmentDate >= trendStart && a.AppointmentDate <= trendEnd)
            .Select(a => new { a.AppointmentDate, a.DoctorId, a.Status })
            .ToListAsync(ct);

        var todayList = windowAppts.Where(a => a.AppointmentDate == jordanToday).ToList();
        var trendDays = Enumerable.Range(0, 14)
            .Select(offset =>
            {
                var d = trendStart.AddDays(offset);
                var dayItems = windowAppts.Where(a => a.AppointmentDate == d).ToList();
                return new
                {
                    date = d,
                    total = dayItems.Count,
                    confirmed = dayItems.Count(a => IsConfirmedLike(a.Status)),
                    completed = dayItems.Count(a => a.Status == AppointmentStatus.Completed),
                    cancelled = dayItems.Count(a => IsCancelledOrRejected(a.Status))
                };
            })
            .ToList();

        var doctors = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Specialty)
            .Where(d => d.ClinicId == clinicId.Value && d.IsActive)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

        var docTotals = (await _db.Appointments
            .AsNoTracking()
            .Where(a => a.ClinicId == clinicId.Value)
            .GroupBy(a => a.DoctorId)
            .Select(g => new { DoctorId = g.Key, TotalCount = g.Count() })
            .ToListAsync(ct))
            .ToDictionary(x => x.DoctorId, x => x.TotalCount);

        var doctorsOverview = doctors.Select(d => new
        {
            id = d.Id,
            fullNameAr = d.FullNameAr,
            titleAr = d.TitleAr,
            specialtyNameAr = d.Specialty?.NameAr ?? "",
            consultationFeeJod = d.ConsultationFeeJod,
            slotDurationMinutes = d.SlotDurationMinutes,
            todayCount = todayList.Count(a => a.DoctorId == d.Id && !IsCancelledOrRejected(a.Status)),
            totalCount = docTotals.GetValueOrDefault(d.Id, 0)
        }).ToList();

        var recentActivity = await _db.AppointmentStatusHistories
            .AsNoTracking()
            .Include(h => h.Appointment)
            .Where(h => h.Appointment != null && h.Appointment.ClinicId == clinicId.Value)
            .OrderByDescending(h => h.ChangedAt)
            .Take(8)
            .Select(h => new
            {
                h.Id,
                h.AppointmentId,
                bookingReference = h.Appointment != null ? h.Appointment.BookingReference : "",
                patientName = h.Appointment != null ? h.Appointment.PatientName : "",
                previousStatus = h.PreviousStatus,
                newStatus = h.NewStatus,
                h.ChangedBy,
                h.ChangedAt,
                h.Reason,
                h.Notes,
                h.Source
            })
            .ToListAsync(ct);

        var recentAppointments = (await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
            .Where(a => a.ClinicId == clinicId.Value)
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(6)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference,
                patientName = a.PatientName,
                doctorNameAr = a.Doctor != null ? a.Doctor.FullNameAr : "",
                appointmentDate = a.AppointmentDate,
                a.StartTime,
                status = a.Status
            })
            .ToListAsync(ct))
            .Select(a => new
            {
                a.Id,
                a.bookingReference,
                a.patientName,
                a.doctorNameAr,
                a.appointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                a.status,
                statusLabelAr = DomainMappers.MapStatusAr(a.status)
            })
            .ToList();

        var upcomingAppointments = (await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.ClinicId == clinicId.Value
                     && a.AppointmentDate >= jordanToday
                     && a.Status != AppointmentStatus.CancelledByPatient
                     && a.Status != AppointmentStatus.CancelledByClinic
                     && a.Status != AppointmentStatus.RejectedByClinic
                     && a.Status != AppointmentStatus.Completed)
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Take(6)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference,
                patientName = a.PatientName,
                patientPhone = a.PatientPhone,
                doctorNameAr = a.Doctor != null ? a.Doctor.FullNameAr : "",
                specialtyNameAr = a.Doctor != null && a.Doctor.Specialty != null ? a.Doctor.Specialty.NameAr : "",
                appointmentDate = a.AppointmentDate,
                a.StartTime,
                status = a.Status
            })
            .ToListAsync(ct))
            .Select(a => new
            {
                a.Id,
                a.bookingReference,
                a.patientName,
                a.patientPhone,
                a.doctorNameAr,
                a.specialtyNameAr,
                a.appointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                a.status,
                statusLabelAr = DomainMappers.MapStatusAr(a.status)
            })
            .ToList();

        return Ok(new
        {
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            clinicNameAr = clinic.NameAr,
            currentUser = new
            {
                id = GetClinicUserId(),
                fullName = GetCurrentFullName(),
                role = GetCurrentRole()
            },
            date = targetDate,
            todayDate = jordanToday,
            autoApproveBookings = clinic.AutoApproveBookings,
            maxPatientsPerHour = clinic.MaxPatientsPerHour,
            googleMapsUrl = clinic.GoogleMapsUrl,
            webhookUrl = clinic.WebhookUrl,
            pendingApprovalCount = pendingCount,
            confirmedTodayCount = confirmedCount,
            completedTodayCount = completedCount,
            cancelledTodayCount = cancelledCount,
            totalTodayCount = scopedTotalCount,
            allTimeTotalCount,
            todayAppointmentsCount = todayList.Count,
            todayPendingCount = todayList.Count(a => a.Status == AppointmentStatus.Pending),
            todayConfirmedCount = todayList.Count(a => IsConfirmedLike(a.Status)),
            todayCompletedCount = todayList.Count(a => a.Status == AppointmentStatus.Completed),
            todayCancelledCount = todayList.Count(a => IsCancelledOrRejected(a.Status)),
            trendDays,
            doctorsOverview,
            recentActivity,
            recentAppointments,
            upcomingAppointments
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpGet("specialties")]
    public async Task<IActionResult> GetSpecialtiesLookup(CancellationToken ct)
    {
        var items = await _db.Specialties
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.NameAr, s.NameEn, s.IconName })
            .ToListAsync(ct);
        return Ok(items);
    }

    [HttpGet("notifications/events")]
    public async Task<IActionResult> GetClinicNotificationEvents(CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinicRefs = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.ClinicId == clinicId.Value && !string.IsNullOrEmpty(a.BookingReference))
            .OrderByDescending(a => a.Id)
            .Take(80)
            .Select(a => a.BookingReference)
            .ToListAsync(ct);

        var recentOutbox = clinicRefs.Count == 0
            ? new List<object>()
            : (await _db.OutboxMessages
                .AsNoTracking()
                .Where(m => clinicRefs.Contains(m.CorrelationId))
                .OrderByDescending(m => m.Id)
                .Take(30)
                .Select(m => new
                {
                    m.Id,
                    m.EventType,
                    status = m.Status.ToString(),
                    m.RetryCount,
                    m.CreatedAt,
                    m.ProcessedAt,
                    m.NextRetryAt,
                    m.LastError,
                    m.CorrelationId
                })
                .ToListAsync(ct))
                .Cast<object>()
                .ToList();

        var recentWebhooks = await _db.WebhookDeliveryLogs
            .AsNoTracking()
            .Where(w => w.ClinicId == clinicId.Value)
            .OrderByDescending(w => w.Id)
            .Take(20)
            .Select(w => new
            {
                w.Id,
                w.AppointmentId,
                w.EventType,
                w.IsSuccess,
                w.ResponseStatusCode,
                w.AttemptCount,
                w.SentAt
            })
            .ToListAsync(ct);

        return Ok(new
        {
            outboxEvents = recentOutbox,
            webhookDeliveries = recentWebhooks
        });
    }
}
