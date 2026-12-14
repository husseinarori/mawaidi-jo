using System.Threading.Channels;

namespace MawaidiClinics.Api.Services;

public record WebhookJob(int AppointmentId, string EventType);

public interface IWebhookQueue
{
    ValueTask EnqueueAsync(WebhookJob job, CancellationToken ct = default);
    IAsyncEnumerable<WebhookJob> ReadAllAsync(CancellationToken ct);
}

public class InMemoryWebhookQueue : IWebhookQueue
{
    private readonly Channel<WebhookJob> _channel;

    public InMemoryWebhookQueue()
    {
        var options = new BoundedChannelOptions(2000)
        {
            FullMode = BoundedChannelFullMode.Wait
        };
        _channel = Channel.CreateBounded<WebhookJob>(options);
    }

    public ValueTask EnqueueAsync(WebhookJob job, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(job, ct);

    public IAsyncEnumerable<WebhookJob> ReadAllAsync(CancellationToken ct)
        => _channel.Reader.ReadAllAsync(ct);
}

public sealed class NoOpWebhookQueue : IWebhookQueue
{
    public ValueTask EnqueueAsync(WebhookJob job, CancellationToken ct = default)
        => ValueTask.CompletedTask;

    public async IAsyncEnumerable<WebhookJob> ReadAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        yield break;
    }
}

public class WebhookBackgroundWorker : BackgroundService
{
    private readonly IWebhookQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WebhookBackgroundWorker> _logger;

    public WebhookBackgroundWorker(
        IWebhookQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<WebhookBackgroundWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("WebhookBackgroundWorker started.");

        await foreach (var job in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<IWebhookDispatcherService>();
                await dispatcher.DispatchAppointmentEventAsync(job.AppointmentId, job.EventType, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing webhook job for AppointmentId={AppointmentId}", job.AppointmentId);
            }
        }
    }
}
