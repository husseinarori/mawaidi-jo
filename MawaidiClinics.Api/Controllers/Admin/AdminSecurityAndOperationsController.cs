using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Admin;

public class AdminSecurityAndOperationsController : AdminControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebhookQueue _webhookQueue;
    private readonly IPasswordSecurityService _passwords;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IOutboxService? _outbox;
    private readonly INotificationChannelRouter? _notificationChannels;

    public AdminSecurityAndOperationsController(
        AppDbContext db,
        IWebhookQueue webhookQueue,
        IPasswordSecurityService passwords,
        ITokenAndSessionService tokens,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider,
        IOutboxService? outbox = null,
        INotificationChannelRouter? notificationChannels = null)
    {
        _db = db;
        _webhookQueue = webhookQueue;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
        _timeProvider = timeProvider;
        _outbox = outbox;
        _notificationChannels = notificationChannels;
    }

    [HttpGet("webhook-logs")]
    public async Task<ActionResult<List<AdminWebhookLogDto>>> GetWebhookLogs(
        [FromQuery] bool? failedOnly,
        CancellationToken ct)
    {
        var query = _db.WebhookDeliveryLogs
            .AsNoTracking()
            .Include(l => l.Clinic)
            .Include(l => l.Appointment)
            .AsQueryable();

        if (failedOnly == true)
            query = query.Where(l => !l.IsSuccess);

        var logs = await query
            .OrderByDescending(l => l.Id)
            .Take(100)
            .Select(l => new AdminWebhookLogDto(
                l.Id,
                l.ClinicId,
                l.Clinic != null ? l.Clinic.NameAr : "",
                l.AppointmentId,
                l.Appointment != null ? l.Appointment.BookingReference : "",
                l.EventType,
                l.ResponseStatusCode,
                l.ResponseBody,
                l.IsSuccess,
                l.AttemptCount,
                l.SentAt
            ))
            .ToListAsync(ct);

        return Ok(logs);
    }

    [HttpPost("webhook-logs/{id:int}/retry")]
    public async Task<IActionResult> RetryWebhookLog(int id, CancellationToken ct)
    {
        var log = await _db.WebhookDeliveryLogs.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (log == null)
            return NotFound(new { message = "سجل الإشعار غير موجود" });

        if (_outbox != null)
        {
            var appt = await _db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == log.AppointmentId, ct);
            if (appt != null)
            {
                _outbox.QueueAppointmentEvent(
                    OutboxEventTypes.AppointmentConfirmed,
                    appt,
                    webhookEventType: log.EventType,
                    correlationId: appt.BookingReference,
                    idempotencyKey: $"admin-webhook-retry:{log.Id}:{Guid.NewGuid():N}");
                await _db.SaveChangesAsync(ct);
            }
        }
        else
        {
            await _webhookQueue.EnqueueAsync(new WebhookJob(log.AppointmentId, log.EventType), ct);
        }

        return Ok(new { message = "تمت إعادة إرسال الـ Webhook إلى الطابور الخلفي" });
    }

    [HttpGet("admins")]
    public async Task<IActionResult> GetSuperAdmins(CancellationToken ct)
    {
        var admins = await _db.SuperAdminAccounts
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Select(a => new
            {
                a.Id,
                a.Username,
                a.FullName,
                a.Email,
                a.IsActive,
                a.MustChangePassword,
                a.MfaEnabled,
                a.FailedLoginCount,
                a.LockoutEndUtc,
                a.LastLoginAtUtc,
                a.CreatedAt
            })
            .ToListAsync(ct);
        return Ok(admins);
    }

    [HttpPost("admins")]
    public async Task<IActionResult> CreateSuperAdmin([FromBody] CreateSuperAdminAccountRequest req, CancellationToken ct)
    {
        var username = req.Username.Trim();
        var lower = username.ToLowerInvariant();
        if (await _db.SuperAdminAccounts.AnyAsync(a => a.Username.ToLower() == lower, ct))
            return Conflict(new { message = "اسم المستخدم الإداري مستخدم مسبقاً" });

        var strength = _passwords.ValidatePasswordStrength(req.Password);
        if (!strength.IsValid)
            return BadRequest(new { message = strength.ErrorMessageAr });

        var admin = new SuperAdminAccount
        {
            Username = username,
            FullName = req.FullName.Trim(),
            Email = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim(),
            PasswordHash = _passwords.HashPassword(req.Password),
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = _timeProvider.UtcNow
        };

        _db.SuperAdminAccounts.Add(admin);
        await _db.SaveChangesAsync(ct);

        await _audit.LogHttpActorAsync("SuperAdminCreated", "SuperAdminAccount", admin.Id.ToString(), "Success", null, new { admin.Username }, ct);
        return Ok(new
        {
            admin.Id,
            admin.Username,
            admin.FullName,
            admin.Email,
            admin.IsActive,
            admin.MustChangePassword,
            admin.CreatedAt
        });
    }

    [HttpPatch("admins/{id:int}/status")]
    public async Task<IActionResult> ToggleSuperAdminStatus(
        int id,
        [FromBody] ToggleSuperAdminStatusRequest? req,
        CancellationToken ct)
    {
        var target = await _db.SuperAdminAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (target == null)
            return NotFound(new { message = "الحساب الإداري غير موجود" });

        var currentAdminId = User.GetActorNumericId();
        var nextState = req?.IsActive ?? !target.IsActive;
        if (currentAdminId.HasValue && currentAdminId.Value == target.Id && !nextState)
            return BadRequest(new { message = "لا يمكنك تعطيل حسابك الإداري أثناء تسجيل الدخول" });

        target.IsActive = nextState;
        await _db.SaveChangesAsync(ct);

        if (!target.IsActive)
            await _tokens.RevokeAllSessionsForActorAsync(SecurityActorTypes.SuperAdmin, target.Id, "SuperAdminDisabled", ct: ct);

        await _audit.LogHttpActorAsync("SuperAdminStatusChanged", "SuperAdminAccount", target.Id.ToString(), "Success", null, new { target.IsActive }, ct);
        return Ok(new { target.Id, target.Username, target.IsActive });
    }

    [HttpPost("sessions/{sessionId:guid}/revoke")]
    public async Task<IActionResult> AdminRevokeSession(Guid sessionId, CancellationToken ct)
    {
        var adminId = User.GetActorNumericId() ?? 0;
        var ok = await _tokens.RevokeSessionByIdAsync(sessionId, SecurityActorTypes.SuperAdmin, adminId, "RevokedBySuperAdmin", isSuperAdminOverride: true, ct: ct);
        if (!ok)
            return NotFound(new { message = "الجلسة غير موجودة" });

        return Ok(new { message = "تم إبطال الجلسة إدارياً", sessionId });
    }

    [HttpPost("clinic-users/{userId:int}/revoke-sessions")]
    public async Task<IActionResult> AdminRevokeClinicUserSessions(int userId, CancellationToken ct)
    {
        var count = await _tokens.RevokeAllSessionsForActorAsync(SecurityActorTypes.ClinicUser, userId, "RevokedBySuperAdmin", ct: ct);
        await _audit.LogHttpActorAsync("AdminRevokedUserSessions", "ClinicUser", userId.ToString(), "Success", null, new { revokedCount = count }, ct);
        return Ok(new { message = "تم إبطال جلسات المستخدم بنجاح", userId, revokedCount = count });
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? action,
        [FromQuery] string? actorType,
        [FromQuery] int? clinicId,
        [FromQuery] string? result,
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(l => l.Action.Contains(action.Trim()));
        if (!string.IsNullOrWhiteSpace(actorType))
            query = query.Where(l => l.ActorType == actorType.Trim());
        if (clinicId.HasValue)
            query = query.Where(l => l.ClinicId == clinicId.Value);
        if (!string.IsNullOrWhiteSpace(result))
            query = query.Where(l => l.Result == result.Trim());
        if (fromUtc.HasValue)
            query = query.Where(l => l.TimestampUtc >= fromUtc.Value);
        if (toUtc.HasValue)
            query = query.Where(l => l.TimestampUtc <= toUtc.Value);

        var totalCount = await query.CountAsync(ct);
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 200);

        var items = await query
            .OrderByDescending(l => l.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(ct);

        return Ok(new { totalCount, page = safePage, pageSize = safeSize, items });
    }

    [HttpGet("outbox")]
    public async Task<IActionResult> GetOutboxMessages(
        [FromQuery] OutboxStatus? status,
        [FromQuery] string? eventType,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = _db.OutboxMessages.AsNoTracking().AsQueryable();
        if (status.HasValue)
            query = query.Where(m => m.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(eventType))
            query = query.Where(m => m.EventType == eventType.Trim());

        var totalCount = await query.CountAsync(ct);
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 200);

        var items = await query
            .OrderByDescending(m => m.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(m => new
            {
                m.Id,
                m.EventType,
                status = m.Status.ToString(),
                statusCode = (int)m.Status,
                m.RetryCount,
                m.CreatedAt,
                m.ProcessedAt,
                m.NextRetryAt,
                m.LastError,
                m.CorrelationId,
                m.IdempotencyKey
            })
            .ToListAsync(ct);

        var metrics = _outbox != null ? await _outbox.GetMetricsAsync(ct) : null;
        return Ok(new { totalCount, page = safePage, pageSize = safeSize, metrics, items });
    }

    [HttpPost("outbox/{id:long}/retry")]
    public async Task<IActionResult> RetryOutboxMessage(long id, CancellationToken ct)
    {
        if (_outbox == null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "خدمة Outbox غير مفعلة" });

        var ok = await _outbox.RetryMessageAsync(id, ct);
        if (!ok)
            return NotFound(new { message = "رسالة Outbox غير موجودة" });

        await _audit.LogHttpActorAsync("OutboxMessageRetryQueued", "OutboxMessage", id.ToString(), "Success", null, null, ct);
        return Ok(new { message = "تمت جدولة إعادة معالجة الرسالة", id });
    }

    [HttpGet("notifications/providers")]
    public IActionResult GetNotificationProvidersStatus()
    {
        var providers = _notificationChannels?.GetProvidersStatus() ?? Array.Empty<NotificationProviderStatusDto>();
        return Ok(new { providers });
    }
}
