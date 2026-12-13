using System.Data;
using System.Text.Json;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MawaidiClinics.Api.Services;

public class OutboxOptions
{
    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 20;
    public int MaxRetries { get; set; } = 5;
    public int BaseRetryDelaySeconds { get; set; } = 30;
    public int MaxRetryDelaySeconds { get; set; } = 1800;
    public int ProcessingLeaseSeconds { get; set; } = 60;
}

public record OutboxAppointmentPayload(
    int AppointmentId,
    string BookingReference,
    int ClinicId,
    int DoctorId,
    string AppointmentDate,
    string StartTime,
    string EndTime,
    string Status,
    string? WebhookEventType,
    int? ReminderLeadMinutes = null);

public record OutboxLagMetricsDto(
    int PendingCount,
    int ProcessingCount,
    int ProcessedCount,
    int FailedCount,
    int StaleProcessingCount,
    double? OldestPendingAgeSeconds);

public interface IOutboxService
{
    OutboxMessage QueueAppointmentEvent(
        string eventType,
        Appointment appointment,
        string? webhookEventType = null,
        string? correlationId = null,
        string? idempotencyKey = null,
        int? reminderLeadMinutes = null);

    Task<int> RecoverStaleProcessingAsync(DateTime utcNow, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxMessage>> ClaimPendingBatchAsync(int batchSize, DateTime utcNow, TimeSpan leaseDuration, CancellationToken ct = default);
    Task ProcessClaimedMessageAsync(long outboxMessageId, int maxRetries, int baseDelaySeconds, int maxDelaySeconds, CancellationToken ct = default);
    Task<bool> RetryMessageAsync(long outboxMessageId, CancellationToken ct = default);
    Task<OutboxLagMetricsDto> GetMetricsAsync(CancellationToken ct = default);
}

public class OutboxService : IOutboxService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;
    private readonly IWebhookDispatcherService _webhookDispatcher;
    private readonly INotificationChannelRouter _channelRouter;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly ILogger<OutboxService> _logger;

    public OutboxService(
        AppDbContext db,
        IWebhookDispatcherService webhookDispatcher,
        INotificationChannelRouter channelRouter,
        IJordanTimeProvider timeProvider,
        ILogger<OutboxService> logger)
    {
        _db = db;
        _webhookDispatcher = webhookDispatcher;
        _channelRouter = channelRouter;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public OutboxMessage QueueAppointmentEvent(
        string eventType,
        Appointment appointment,
        string? webhookEventType = null,
        string? correlationId = null,
        string? idempotencyKey = null,
        int? reminderLeadMinutes = null)
    {
        var utcNow = _timeProvider.UtcNow;
        var payloadObj = new OutboxAppointmentPayload(
            AppointmentId: appointment.Id,
            BookingReference: appointment.BookingReference,
            ClinicId: appointment.ClinicId,
            DoctorId: appointment.DoctorId,
            AppointmentDate: appointment.AppointmentDate.ToString("yyyy-MM-dd"),
            StartTime: appointment.StartTime.ToString(@"hh\:mm"),
            EndTime: appointment.EndTime.ToString(@"hh\:mm"),
            Status: appointment.Status.ToString(),
            WebhookEventType: webhookEventType,
            ReminderLeadMinutes: reminderLeadMinutes);

        var corr = string.IsNullOrWhiteSpace(correlationId)
            ? $"appt-{appointment.Id}-{Guid.NewGuid().ToString("N")[..12]}"
            : correlationId.Trim();
        if (corr.Length > 80) corr = corr[..80];

        var idem = string.IsNullOrWhiteSpace(idempotencyKey)
            ? $"{eventType}:{appointment.Id}:{Guid.NewGuid():N}"
            : idempotencyKey.Trim();
        if (idem.Length > 180) idem = idem[..180];

        var msg = new OutboxMessage
        {
            EventType = eventType,
            Payload = JsonSerializer.Serialize(payloadObj, JsonOpts),
            CreatedAt = utcNow,
            Status = OutboxStatus.Pending,
            RetryCount = 0,
            NextRetryAt = utcNow,
            CorrelationId = corr,
            IdempotencyKey = idem
        };

        _db.OutboxMessages.Add(msg);
        return msg;
    }

    public async Task<int> RecoverStaleProcessingAsync(DateTime utcNow, CancellationToken ct = default)
    {
        var stale = await _db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Processing && m.NextRetryAt != null && m.NextRetryAt <= utcNow)
            .ToListAsync(ct);

        if (stale.Count == 0)
            return 0;

        foreach (var msg in stale)
        {
            msg.Status = OutboxStatus.Pending;
            msg.NextRetryAt = utcNow;
            msg.LastError = TrimError("Recovered from stale Processing lease after worker interruption/restart");
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogWarning("Recovered {Count} stale Processing outbox messages back to Pending.", stale.Count);
        return stale.Count;
    }

    public async Task<IReadOnlyList<OutboxMessage>> ClaimPendingBatchAsync(
        int batchSize,
        DateTime utcNow,
        TimeSpan leaseDuration,
        CancellationToken ct = default)
    {
        var safeBatch = Math.Clamp(batchSize, 1, 200);
        var leaseUntil = utcNow.Add(leaseDuration);

        if (_db.Database.IsSqlServer())
        {
            var claimedIds = new List<long>();
            var strategy = _db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                var conn = _db.Database.GetDbConnection();
                if (conn.State != ConnectionState.Open)
                    await conn.OpenAsync(ct);

                await using var cmd = conn.CreateCommand();
                cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                cmd.CommandText = @"
EXEC @lockRes = sp_getapplock @Resource = 'mawaidi:outbox:claim', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
IF @lockRes < 0 RETURN;
WITH cte AS (
    SELECT TOP (@batchSize) Id
    FROM OutboxMessages WITH (ROWLOCK, READPAST)
    WHERE Status = 0 AND (NextRetryAt IS NULL OR NextRetryAt <= @utcNow)
    ORDER BY Id ASC
)
UPDATE o
SET o.Status = 1,
    o.NextRetryAt = @leaseUntil
OUTPUT INSERTED.Id
FROM OutboxMessages o
INNER JOIN cte ON o.Id = cte.Id;";

                AddParam(cmd, "@batchSize", DbType.Int32, safeBatch);
                AddParam(cmd, "@utcNow", DbType.DateTime2, utcNow);
                AddParam(cmd, "@leaseUntil", DbType.DateTime2, leaseUntil);
                var lockParam = cmd.CreateParameter();
                lockParam.ParameterName = "@lockRes";
                lockParam.DbType = DbType.Int32;
                lockParam.Direction = ParameterDirection.Output;
                cmd.Parameters.Add(lockParam);

                claimedIds.Clear();
                await using (var reader = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await reader.ReadAsync(ct))
                        claimedIds.Add(reader.GetInt64(0));
                }

                await tx.CommitAsync(ct);
            });

            if (claimedIds.Count == 0)
                return Array.Empty<OutboxMessage>();

            return await _db.OutboxMessages
                .AsNoTracking()
                .Where(m => claimedIds.Contains(m.Id))
                .OrderBy(m => m.Id)
                .ToListAsync(ct);
        }

        // Non-SQL Server fallback
        var candidates = await _db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Pending && (m.NextRetryAt == null || m.NextRetryAt <= utcNow))
            .OrderBy(m => m.Id)
            .Take(safeBatch)
            .ToListAsync(ct);

        if (candidates.Count == 0)
            return Array.Empty<OutboxMessage>();

        foreach (var item in candidates)
        {
            item.Status = OutboxStatus.Processing;
            item.NextRetryAt = leaseUntil;
        }
        await _db.SaveChangesAsync(ct);
        return candidates;
    }

    public async Task ProcessClaimedMessageAsync(
        long outboxMessageId,
        int maxRetries,
        int baseDelaySeconds,
        int maxDelaySeconds,
        CancellationToken ct = default)
    {
        var msg = await _db.OutboxMessages.FirstOrDefaultAsync(m => m.Id == outboxMessageId, ct);
        if (msg == null || msg.Status == OutboxStatus.Processed || msg.Status == OutboxStatus.Failed)
            return;

        var utcNow = _timeProvider.UtcNow;

        try
        {
            var payload = JsonSerializer.Deserialize<OutboxAppointmentPayload>(msg.Payload, JsonOpts);
            if (payload == null)
            {
                MarkFailedPermanent(msg, "Outbox payload could not be deserialized.");
                await _db.SaveChangesAsync(ct);
                return;
            }

            var appt = await _db.Appointments
                .IgnoreQueryFilters()
                .Include(a => a.Clinic)
                .Include(a => a.Doctor)
                .FirstOrDefaultAsync(a => a.Id == payload.AppointmentId, ct);

            if (appt == null)
            {
                MarkProcessed(msg, utcNow, null);
                await _db.SaveChangesAsync(ct);
                return;
            }

            if (msg.EventType == OutboxEventTypes.AppointmentReminder)
            {
                var stillActive = appt.Status == AppointmentStatus.Confirmed || appt.Status == AppointmentStatus.SyncedWithClinic;
                var slotMatches = appt.AppointmentDate.ToString("yyyy-MM-dd") == payload.AppointmentDate
                               && appt.StartTime.ToString(@"hh\:mm") == payload.StartTime;
                if (!stillActive || !slotMatches)
                {
                    MarkProcessed(msg, utcNow, "Skipped stale/inactive reminder target");
                    await _db.SaveChangesAsync(ct);
                    return;
                }

                // Idempotent in-app reminder notification insertion
                var reminderTitleAr = "تذكير بموعدك القادم";
                var reminderTitleEn = "Upcoming Appointment Reminder";
                var reminderBodyAr = $"نذكّرك بموعدك ({appt.BookingReference}) لدى {appt.Clinic?.NameAr ?? ""} مع {appt.Doctor?.FullNameAr ?? ""} بتاريخ {appt.AppointmentDate:yyyy-MM-dd} الساعة {appt.StartTime:hh\\:mm}.";
                var reminderBodyEn = $"Reminder for booking {appt.BookingReference} at {appt.Clinic?.NameEn ?? ""} on {appt.AppointmentDate:yyyy-MM-dd} at {appt.StartTime:hh\\:mm}.";

                var alreadyNotified = await _db.PatientNotifications
                    .AnyAsync(n => n.AppointmentId == appt.Id && n.Type == "AppointmentReminder" && n.BodyAr == reminderBodyAr, ct);
                if (!alreadyNotified)
                {
                    _db.PatientNotifications.Add(new PatientNotification
                    {
                        PatientPhone = appt.PatientPhone,
                        AppointmentId = appt.Id,
                        BookingReference = appt.BookingReference,
                        Type = "AppointmentReminder",
                        TitleAr = reminderTitleAr,
                        TitleEn = reminderTitleEn,
                        BodyAr = reminderBodyAr,
                        BodyEn = reminderBodyEn,
                        IsRead = false,
                        CreatedAt = utcNow
                    });
                }
            }

            // Dispatch webhook reliably when clinic configures a WebhookUrl
            if (!string.IsNullOrWhiteSpace(payload.WebhookEventType) &&
                appt.Clinic != null &&
                !string.IsNullOrWhiteSpace(appt.Clinic.WebhookUrl))
            {
                var webhookOk = await _webhookDispatcher.DispatchAppointmentEventWithResultAsync(
                    appt.Id,
                    payload.WebhookEventType,
                    msg.IdempotencyKey,
                    ct);
                if (!webhookOk)
                {
                    throw new InvalidOperationException($"Webhook delivery failed for {payload.WebhookEventType} ({appt.BookingReference}).");
                }
            }

            // Dispatch extensible channels (FCM/SMS/WhatsApp/Email); skip gracefully if unconfigured,
            // throw if enabled + configured provider fails externally.
            var patientAccount = await _db.PatientAccounts
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Phone == appt.PatientPhone, ct);

            var dispatchAllowedByPatient = patientAccount?.NotificationsEnabled ?? true;
            if (dispatchAllowedByPatient)
            {
                var channelMsg = new NotificationChannelMessage(
                    OutboxMessageId: msg.Id,
                    EventType: msg.EventType,
                    IdempotencyKey: msg.IdempotencyKey,
                    CorrelationId: msg.CorrelationId,
                    ClinicId: appt.ClinicId,
                    AppointmentId: appt.Id,
                    BookingReference: appt.BookingReference,
                    ClinicNameAr: appt.Clinic?.NameAr ?? "",
                    DoctorNameAr: appt.Doctor?.FullNameAr ?? "",
                    PatientPhone: appt.PatientPhone,
                    PatientEmail: patientAccount?.Email,
                    PreferredLanguage: patientAccount?.PreferredLanguage ?? "ar",
                    AppointmentDate: payload.AppointmentDate,
                    StartTime: payload.StartTime,
                    Status: appt.Status.ToString(),
                    DeviceToken: patientAccount?.FcmDeviceToken);

                await _channelRouter.DispatchAsync(channelMsg, ct);
            }

            MarkProcessed(msg, utcNow, null);
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            msg.RetryCount += 1;
            msg.LastError = SanitizeError(ex);
            if (msg.RetryCount >= Math.Max(1, maxRetries))
            {
                msg.Status = OutboxStatus.Failed;
                msg.NextRetryAt = null;
                _logger.LogError(ex, "OutboxMessage {Id} ({EventType}) permanently Failed after {Retries} retries.",
                    msg.Id, msg.EventType, msg.RetryCount);
            }
            else
            {
                var delay = ComputeExponentialBackoff(msg.RetryCount, baseDelaySeconds, maxDelaySeconds);
                msg.Status = OutboxStatus.Pending;
                msg.NextRetryAt = utcNow.Add(delay);
                _logger.LogWarning(ex, "OutboxMessage {Id} ({EventType}) scheduled for retry {Retry} at {NextRetryAt}.",
                    msg.Id, msg.EventType, msg.RetryCount, msg.NextRetryAt);
            }

            await _db.SaveChangesAsync(ct);
        }
    }

    public static TimeSpan ComputeExponentialBackoff(int retryCount, int baseDelaySeconds, int maxDelaySeconds)
    {
        var safeAttempt = Math.Max(1, retryCount);
        var exp = Math.Pow(2, safeAttempt - 1);
        var rawSeconds = Math.Clamp(baseDelaySeconds * exp, 1, Math.Max(baseDelaySeconds, maxDelaySeconds));
        return TimeSpan.FromSeconds(rawSeconds);
    }

    public async Task<bool> RetryMessageAsync(long outboxMessageId, CancellationToken ct = default)
    {
        var msg = await _db.OutboxMessages.FirstOrDefaultAsync(m => m.Id == outboxMessageId, ct);
        if (msg == null)
            return false;

        msg.Status = OutboxStatus.Pending;
        msg.NextRetryAt = _timeProvider.UtcNow;
        msg.LastError = null;
        if (msg.RetryCount > 0)
            msg.RetryCount -= 1;

        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<OutboxLagMetricsDto> GetMetricsAsync(CancellationToken ct = default)
    {
        var utcNow = _timeProvider.UtcNow;
        var grouped = await _db.OutboxMessages
            .AsNoTracking()
            .GroupBy(m => m.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var staleCount = await _db.OutboxMessages
            .AsNoTracking()
            .CountAsync(m => m.Status == OutboxStatus.Processing && m.NextRetryAt != null && m.NextRetryAt <= utcNow, ct);

        var oldestPendingCreated = await _db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.Status == OutboxStatus.Pending)
            .OrderBy(m => m.CreatedAt)
            .Select(m => (DateTime?)m.CreatedAt)
            .FirstOrDefaultAsync(ct);

        double? oldestAgeSeconds = oldestPendingCreated.HasValue
            ? Math.Max(0, (utcNow - oldestPendingCreated.Value).TotalSeconds)
            : null;

        return new OutboxLagMetricsDto(
            PendingCount: grouped.FirstOrDefault(x => x.Key == OutboxStatus.Pending)?.Count ?? 0,
            ProcessingCount: grouped.FirstOrDefault(x => x.Key == OutboxStatus.Processing)?.Count ?? 0,
            ProcessedCount: grouped.FirstOrDefault(x => x.Key == OutboxStatus.Processed)?.Count ?? 0,
            FailedCount: grouped.FirstOrDefault(x => x.Key == OutboxStatus.Failed)?.Count ?? 0,
            StaleProcessingCount: staleCount,
            OldestPendingAgeSeconds: oldestAgeSeconds);
    }

    private static void MarkProcessed(OutboxMessage msg, DateTime utcNow, string? note)
    {
        msg.Status = OutboxStatus.Processed;
        msg.ProcessedAt = utcNow;
        msg.NextRetryAt = null;
        if (!string.IsNullOrWhiteSpace(note))
            msg.LastError = TrimError(note);
    }

    private static void MarkFailedPermanent(OutboxMessage msg, string error)
    {
        msg.Status = OutboxStatus.Failed;
        msg.NextRetryAt = null;
        msg.LastError = TrimError(error);
    }

    private static string TrimError(string message)
        => message.Length > 980 ? message[..980] : message;

    private static string SanitizeError(Exception ex)
    {
        var raw = (ex.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        // Redact internal/external URLs, bearer tokens, or query credentials before persisting to OutboxMessages.LastError
        raw = System.Text.RegularExpressions.Regex.Replace(raw, @"https?://[^\s]+", "[url-redacted]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        raw = System.Text.RegularExpressions.Regex.Replace(raw, @"(bearer|token|secret|key|password)\s*[:=]\s*[^\s,;]+", "$1=[redacted]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (raw.Length > 220) raw = raw[..220];
        return TrimError($"DeliveryFailed ({ex.GetType().Name}): {raw}");
    }

    private static void AddParam(IDbCommand cmd, string name, DbType type, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.DbType = type;
        p.Value = value;
        cmd.Parameters.Add(p);
    }
}
