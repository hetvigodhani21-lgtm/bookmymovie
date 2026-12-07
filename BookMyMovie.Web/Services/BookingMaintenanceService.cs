using BookMyMovie.Web.Options;
using BookMyMovie.Web.Services.Payments;
using Microsoft.Extensions.Options;

namespace BookMyMovie.Web.Services;

/// <summary>
/// Periodic housekeeping: reconciles payments whose browser callback never arrived, releases expired
/// seat holds and sends or retries refunds. Each step runs in its own scope and failures are logged,
/// never allowed to stop the host.
/// </summary>
public sealed class BookingMaintenanceService(
    IServiceScopeFactory scopeFactory,
    IOptions<JobOptions> options,
    ILogger<BookingMaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, options.Value.SweepSeconds)));
        try
        {
            do
            {
                await RunStepAsync("reconcile payments", (services, ct) => services.GetRequiredService<PaymentProcessor>().ReconcilePendingAsync(ct), stoppingToken);
                await RunStepAsync("expire seat holds", (services, ct) => services.GetRequiredService<SeatReservationService>().ExpireStaleBookingsAsync(ct), stoppingToken);
                await RunStepAsync("send refunds", (services, ct) => services.GetRequiredService<RefundService>().RetryDueRefundsAsync(ct), stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunStepAsync(string name, Func<IServiceProvider, CancellationToken, Task> step, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await step(scope.ServiceProvider, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Booking maintenance step '{Step}' failed", name);
        }
    }
}
