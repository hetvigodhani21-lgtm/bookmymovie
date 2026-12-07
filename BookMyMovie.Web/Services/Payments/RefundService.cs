using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Services.Payments;

/// <summary>
/// Sends refunds that were recorded as Pending inside a booking transaction. Gateway calls happen
/// here, after the commit, and are retried by the background job.
/// </summary>
public sealed class RefundService(AppDbContext db, IPaymentGateway gateway, IAppClock clock, ILogger<RefundService> logger)
{
    public const int MaxAutomaticAttempts = 5;

    public async Task<bool> TryRefundAsync(int paymentId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.Include(p => p.Booking).FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);
        if (payment is null
            || payment.RefundStatus is not (RefundStatus.Pending or RefundStatus.Failed)
            || payment.RazorpayPaymentId is null)
        {
            return false;
        }

        if (payment.Provider != gateway.Name)
        {
            logger.LogWarning("Refund for payment {PaymentId} skipped: it belongs to provider {Provider}", payment.Id, payment.Provider);
            return false;
        }

        var amount = Money.ToPaise(payment.RefundAmount);
        try
        {
            // If an earlier attempt reached the gateway but we never saw the response, don't refund twice.
            var current = await gateway.FetchPaymentAsync(payment.RazorpayPaymentId, cancellationToken);
            if (current.AmountRefunded >= amount)
            {
                payment.RefundStatus = RefundStatus.Processed;
                payment.RefundedAt ??= clock.Now;
                payment.RefundError = null;
            }
            else
            {
                var refund = await gateway.RefundAsync(
                    payment.RazorpayPaymentId, amount, $"{payment.Booking.BookingReference}-R{payment.Id}", cancellationToken);
                payment.RazorpayRefundId = refund.Id;
                if (refund.Status == "failed")
                {
                    payment.RefundStatus = RefundStatus.Failed;
                    payment.RefundError = "Razorpay reported the refund as failed.";
                }
                else
                {
                    payment.RefundStatus = RefundStatus.Processed;
                    payment.RefundedAt = clock.Now;
                    payment.RefundError = null;
                }
            }
        }
        catch (PaymentGatewayException ex)
        {
            payment.RefundStatus = RefundStatus.Failed;
            payment.RefundError = Text.Truncate(ex.Message, 500);
            logger.LogWarning("Refund for payment {GatewayPaymentId} failed: {Error}", payment.RazorpayPaymentId, ex.Message);
        }

        payment.RefundAttempts++;
        await db.SaveChangesAsync(cancellationToken);

        if (payment.RefundStatus == RefundStatus.Processed)
        {
            logger.LogInformation(
                "Refunded {Amount} for booking {Reference} (payment {GatewayPaymentId})",
                payment.RefundAmount, payment.Booking.BookingReference, payment.RazorpayPaymentId);
        }

        return payment.RefundStatus == RefundStatus.Processed;
    }

    /// <summary>Background sweep: sends pending refunds and retries failed ones a few times.</summary>
    public async Task RetryDueRefundsAsync(CancellationToken cancellationToken)
    {
        // Give the request that queued a refund a minute to send it itself.
        var due = clock.Now.AddMinutes(-1);
        var paymentIds = await db.Payments.AsNoTracking()
            .Where(p => (p.RefundStatus == RefundStatus.Pending || p.RefundStatus == RefundStatus.Failed)
                        && p.RefundAttempts < MaxAutomaticAttempts
                        && p.RefundRequestedAt <= due
                        && p.Provider == gateway.Name)
            .OrderBy(p => p.RefundRequestedAt)
            .Select(p => p.Id)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var paymentId in paymentIds)
        {
            await TryRefundAsync(paymentId, cancellationToken);
        }
    }
}
