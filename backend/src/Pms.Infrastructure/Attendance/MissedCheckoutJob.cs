using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pms.Application.Attendance;

namespace Pms.Infrastructure.Attendance;

/// <summary>
/// Closes days still open at 11:59 PM IST as Missed Checkout. It checks every minute rather than sleeping until
/// 11:59, so a restart or a pause in the server never leaves a day open: the next check catches up.
/// </summary>
public class MissedCheckoutJob(IServiceScopeFactory scopes, IConfiguration config, ILogger<MissedCheckoutJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, config.GetValue("Jobs:MissedCheckout:IntervalSeconds", 60)));
        using var timer = new PeriodicTimer(interval);

        try
        {
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var closed = await scope.ServiceProvider.GetRequiredService<IMissedCheckoutProcessor>().CloseStaleDaysAsync(ct);
            if (closed > 0)
                log.LogInformation("Missed-checkout job closed {Count} day(s)", closed);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // One failed pass must not stop the job; the next minute tries again.
            log.LogError(ex, "Missed-checkout job failed");
        }
    }
}
