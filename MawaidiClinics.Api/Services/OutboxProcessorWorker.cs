using Microsoft.Extensions.Options;

namespace MawaidiClinics.Api.Services;

public class OutboxProcessorWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IOptionsMonitor<OutboxOptions> _options;
    private readonly ILogger<OutboxProcessorWorker> _logger;

    public OutboxProcessorWorker(
        IServiceScopeFactory scopeFactory,
        IJordanTimeProvider timeProvider,
        IOptionsMonitor<OutboxOptions> options,
        ILogger<OutboxProcessorWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("OutboxProcessorWorker started.");

        // Immediate startup stale-recovery pass
        try
        {
            await RunCycleAsync(recoverStale: true, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during initial OutboxProcessorWorker cycle.");
        }

        var cycleCount = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var opts = _options.CurrentValue;
            var delay = TimeSpan.FromSeconds(Math.Clamp(opts.PollIntervalSeconds, 1, 120));
            try
            {
                await Task.Delay(delay, stoppingToken);
                if (!opts.Enabled)
                    continue;

                cycleCount++;
                await RunCycleAsync(recoverStale: cycleCount % 6 == 0, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "OutboxProcessorWorker cycle failed.");
            }
        }
    }

    public async Task<int> RunCycleAsync(bool recoverStale = true, CancellationToken ct = default)
    {
        var opts = _options.CurrentValue;
        using var scope = _scopeFactory.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxService>();

        var utcNow = _timeProvider.UtcNow;
        if (recoverStale)
            await outbox.RecoverStaleProcessingAsync(utcNow, ct);

        var claimed = await outbox.ClaimPendingBatchAsync(
            opts.BatchSize,
            utcNow,
            TimeSpan.FromSeconds(Math.Clamp(opts.ProcessingLeaseSeconds, 10, 600)),
            ct);

        foreach (var item in claimed)
        {
            await outbox.ProcessClaimedMessageAsync(
                item.Id,
                opts.MaxRetries,
                opts.BaseRetryDelaySeconds,
                opts.MaxRetryDelaySeconds,
                ct);
        }

        return claimed.Count;
    }
}
