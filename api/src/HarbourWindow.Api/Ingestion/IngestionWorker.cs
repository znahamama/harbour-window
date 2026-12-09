using Microsoft.Extensions.Options;

namespace HarbourWindow.Api.Ingestion;

/// <summary>
/// Runs <see cref="IngestionEngine"/>: warm-up at startup, then one tick at every :00, :15, :30 and :45 UTC.
/// Every tick sits in its own try/catch: since .NET 6 an unhandled exception in a BackgroundService stops the
/// whole host, API included. Only the stopping token ends the loop.
/// </summary>
internal sealed partial class IngestionWorker(
    IngestionEngine engine,
    IOptions<IngestionOptions> options,
    TimeProvider time,
    ILogger<IngestionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = options.Value.TickInterval;
        if (!options.Value.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        try
        {
            await GuardAsync(() => engine.WarmAsync(stoppingToken), "Warm-up", stoppingToken).ConfigureAwait(false);

            // Start the timer on a boundary: a PeriodicTimer ticks at fixed intervals from its creation, so it stays aligned.
            var first = IngestionSchedule.NextTick(time.GetUtcNow(), interval);
            await Task.Delay(first - time.GetUtcNow(), time, stoppingToken).ConfigureAwait(false);

            using var timer = new PeriodicTimer(interval, time);
            do
            {
                await GuardAsync(() => engine.RunTickAsync(stoppingToken), "Tick", stoppingToken).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private async Task GuardAsync(Func<Task> work, string what, CancellationToken stoppingToken)
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            LogFailed(logger, e, what);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ingestion is disabled (Ingestion:Enabled=false)")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "{What} failed; the worker keeps running")]
    private static partial void LogFailed(ILogger logger, Exception exception, string what);
}
