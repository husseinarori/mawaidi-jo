using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MawaidiClinics.Api.Services;

public class ReminderOptions
{
    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 60;
    public int[] LeadMinutes { get; set; } = new[] { 1440, 120 };
    public int WindowToleranceMinutes { get; set; } = 15;
}

public class AppointmentReminderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IOptionsMonitor<ReminderOptions> _options;
    private readonly ILogger<AppointmentReminderWorker> _logger;

    public AppointmentReminderWorker(
        IServiceScopeFactory scopeFactory,
        IJordanTimeProvider timeProvider,
        IOptionsMonitor<ReminderOptions> options,
        ILogger<AppointmentReminderWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("AppointmentReminderWorker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var opts = _options.CurrentValue;
            var delay = TimeSpan.FromSeconds(Math.Clamp(opts.PollIntervalSeconds, 5, 900));
            try
            {
                await Task.Delay(delay, stoppingToken);
                if (!opts.Enabled)
                    continue;

                await ScheduleDueRemindersAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AppointmentReminderWorker cycle failed.");
            }
        }
    }

    public async Task<int> ScheduleDueRemindersAsync(CancellationToken ct = default)
    {
        var opts = _options.CurrentValue;
        var leadList = (opts.LeadMinutes ?? Array.Empty<int>())
            .Where(m => m > 0)
            .Distinct()
            .OrderByDescending(m => m)
            .ToArray();

        if (!opts.Enabled || leadList.Length == 0)
            return 0;

        var jordanNow = _timeProvider.JordanNow;
        var maxLeadDays = (int)Math.Ceiling(leadList.Max() / 1440.0) + 1;
        var fromDate = DateOnly.FromDateTime(jordanNow);
        var toDate = fromDate.AddDays(maxLeadDays);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxService>();

        var activeAppointments = await db.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.AppointmentDate >= fromDate &&
                        a.AppointmentDate <= toDate &&
                        (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.SyncedWithClinic))
            .ToListAsync(ct);

        if (activeAppointments.Count == 0)
            return 0;

        var candidateKeys = new List<(Appointment Appt, int LeadMinutes, string Key)>();
        var tolerance = Math.Max(1, opts.WindowToleranceMinutes);

        foreach (var appt in activeAppointments)
        {
            var apptLocal = appt.AppointmentDate.ToDateTime(TimeOnly.FromTimeSpan(appt.StartTime));
            var minutesUntil = (apptLocal - jordanNow).TotalMinutes;
            if (minutesUntil <= 0)
                continue;

            foreach (var lead in leadList)
            {
                if (minutesUntil <= lead && minutesUntil >= Math.Max(0.1, lead - tolerance))
                {
                    var key = BuildReminderIdempotencyKey(appt, lead);
                    candidateKeys.Add((appt, lead, key));
                }
            }
        }

        if (candidateKeys.Count == 0)
            return 0;

        var keyList = candidateKeys.Select(c => c.Key).Distinct().ToList();
        var existingKeysList = await db.OutboxMessages
            .AsNoTracking()
            .Where(m => keyList.Contains(m.IdempotencyKey))
            .Select(m => m.IdempotencyKey)
            .ToListAsync(ct);
        var existingKeys = new HashSet<string>(existingKeysList, StringComparer.Ordinal);

        var enqueued = 0;
        foreach (var item in candidateKeys)
        {
            if (existingKeys.Contains(item.Key))
                continue;

            existingKeys.Add(item.Key);
            outbox.QueueAppointmentEvent(
                OutboxEventTypes.AppointmentReminder,
                item.Appt,
                webhookEventType: "appointment.reminder",
                correlationId: $"rem-{item.Appt.Id}-{item.LeadMinutes}",
                idempotencyKey: item.Key,
                reminderLeadMinutes: item.LeadMinutes);
            enqueued++;
        }

        if (enqueued > 0)
            await db.SaveChangesAsync(ct);

        return enqueued;
    }

    public static string BuildReminderIdempotencyKey(Appointment appt, int leadMinutes)
        => $"reminder:{appt.Id}:{appt.AppointmentDate:yyyyMMdd}:{appt.StartTime:hhmm}:{leadMinutes}";
}
