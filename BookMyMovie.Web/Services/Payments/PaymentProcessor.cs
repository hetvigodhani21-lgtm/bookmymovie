using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services.Email;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Services.Payments;

public enum PaymentOutcome
{
    Confirmed,
    AlreadyConfirmed,
    Refunded,
    Failed,
    Invalid,
}

public sealed record PaymentResult(PaymentOutcome Outcome, string? BookingReference, string Message)
{
    public bool Succeeded => Outcome is PaymentOutcome.Confirmed or PaymentOutcome.AlreadyConfirmed;
}

/// <summary>
/// Turns a gateway payment into a confirmed booking, or into a refund when the booking can't be honoured.
/// Used by both the browser callback and the reconciliation job, and safe to run more than once for the same payment.
/// </summary>
public sealed class PaymentProcessor(
    AppDbContext db,
    IPaymentGateway gateway,
    IAppClock clock,
    RefundService refunds,
    BookingNotifier notifier,
    ILogger<PaymentProcessor> logger)
{
    /// <summary>Orders younger than this are left to the browser callback.</summary>
    public static readonly TimeSpan ReconcileAfter = TimeSpan.FromMinutes(3);

    /// <summary>Orders with no successful payment after this long stop being polled.</summary>
    public static readonly TimeSpan AbandonAfter = TimeSpan.FromMinutes(45);

    /// <param name="signature">Checkout signature from the browser; null when the caller fetched the payment from the gateway itself.</param>
    public async Task<PaymentResult> ProcessAsync(
        int paymentId, string gatewayPaymentId, string? signature, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => new { p.Id, p.Provider, p.RazorpayOrderId, p.Amount, p.Booking.ShowId, p.Booking.BookingReference })
            .FirstOrDefaultAsync(cancellationToken);
        if (payment?.RazorpayOrderId is null)
        {
            return new PaymentResult(PaymentOutcome.Invalid, null, "Payment not found.");
        }

        if (payment.Provider != gateway.Name)
        {
            return new PaymentResult(PaymentOutcome.Invalid, payment.BookingReference, "This payment was made with a different payment provider.");
        }

        // Always verify against the order id stored for this payment, never one supplied by the browser.
        if (signature is not null && !gateway.VerifySignature(payment.RazorpayOrderId, gatewayPaymentId, signature))
        {
            logger.LogWarning("Rejected a payment callback with an invalid signature for order {OrderId}", payment.RazorpayOrderId);
            return new PaymentResult(
                PaymentOutcome.Invalid,
                payment.BookingReference,
                "We could not verify this payment. If any money was deducted it will be refunded automatically.");
        }

        GatewayPayment gatewayPayment;
        try
        {
            gatewayPayment = await gateway.FetchPaymentAsync(gatewayPaymentId, cancellationToken);
            if (gatewayPayment.OrderId != payment.RazorpayOrderId)
            {
                logger.LogWarning("Payment {GatewayPaymentId} does not belong to order {OrderId}", gatewayPaymentId, payment.RazorpayOrderId);
                return new PaymentResult(PaymentOutcome.Invalid, payment.BookingReference, "This payment does not belong to your booking.");
            }

            if (!string.Equals(gatewayPayment.Currency, "INR", StringComparison.OrdinalIgnoreCase)
                || gatewayPayment.Amount != Money.ToPaise(payment.Amount))
            {
                logger.LogError(
                    "Payment {GatewayPaymentId} amount {Amount} {Currency} does not match order {OrderId}",
                    gatewayPaymentId, gatewayPayment.Amount, gatewayPayment.Currency, payment.RazorpayOrderId);
                return new PaymentResult(PaymentOutcome.Invalid, payment.BookingReference, "The payment amount did not match your booking.");
            }

            if (gatewayPayment.Status == "authorized")
            {
                gatewayPayment = await gateway.CaptureAsync(gatewayPayment.Id, gatewayPayment.Amount, gatewayPayment.Currency, cancellationToken);
            }
        }
        catch (PaymentGatewayException ex)
        {
            await RecordErrorAsync(payment.Id, ex.Message, cancellationToken);
            return new PaymentResult(
                PaymentOutcome.Failed,
                payment.BookingReference,
                "We couldn't confirm your payment with Razorpay just yet. If money was deducted, your booking will be confirmed or refunded automatically within a few minutes.");
        }

        if (gatewayPayment.Status != "captured")
        {
            await RecordErrorAsync(payment.Id, gatewayPayment.ErrorDescription ?? $"Payment status is '{gatewayPayment.Status}'.", cancellationToken);
            return new PaymentResult(PaymentOutcome.Failed, payment.BookingReference, "The payment was not completed. Please try again.");
        }

        return await SettleAsync(payment.Id, payment.ShowId, gatewayPayment, cancellationToken);
    }

    private async Task<PaymentResult> SettleAsync(
        int paymentId, int showId, GatewayPayment gatewayPayment, CancellationToken cancellationToken)
    {
        PaymentOutcome outcome;
        string message;
        int bookingId;
        string reference;
        var refundRequested = false;

        await using (var transaction = await db.BeginShowTransactionAsync(showId, cancellationToken))
        {
            var now = clock.Now;
            var payment = await db.Payments.FirstAsync(p => p.Id == paymentId, cancellationToken);
            var booking = await db.Bookings
                .Include(b => b.Show)
                .Include(b => b.Seats)
                .FirstAsync(b => b.Id == payment.BookingId, cancellationToken);
            bookingId = booking.Id;
            reference = booking.BookingReference;

            if (payment.Status == PaymentStatus.Captured && payment.RazorpayPaymentId == gatewayPayment.Id)
            {
                // A replayed callback, or the reconciliation job got here first. Nothing to change.
                return booking.Status == BookingStatus.Confirmed && payment.RefundStatus == RefundStatus.None
                    ? new PaymentResult(PaymentOutcome.AlreadyConfirmed, reference, "Your booking is confirmed.")
                    : new PaymentResult(PaymentOutcome.Refunded, reference, "This payment could not be used for the booking and is being refunded.");
            }

            payment.RazorpayPaymentId = gatewayPayment.Id;
            payment.Status = PaymentStatus.Captured;
            payment.CapturedAt = now;
            payment.Method = Text.Truncate(gatewayPayment.Method, 30);
            payment.LastError = null;

            var payable = booking.Status is BookingStatus.PendingPayment or BookingStatus.Expired
                          && !booking.Show.IsCancelled
                          && booking.Show.StartTime > now
                          && payment.Amount == booking.TotalAmount;

            if (booking.Status == BookingStatus.Confirmed)
            {
                refundRequested = RequestRefund(payment, payment.Amount, now);
                outcome = PaymentOutcome.Refunded;
                message = "Your booking was already confirmed with another payment, so this duplicate payment is being refunded.";
            }
            else if (payable && await TryBookSeatsAsync(booking, now, cancellationToken))
            {
                booking.Status = BookingStatus.Confirmed;
                booking.ConfirmedAt = now;
                booking.CancellationReason = null;
                if (booking.CouponId is int couponId)
                {
                    await db.Coupons
                        .Where(c => c.Id == couponId)
                        .ExecuteUpdateAsync(s => s.SetProperty(c => c.TimesUsed, c => c.TimesUsed + 1), cancellationToken);
                }

                outcome = PaymentOutcome.Confirmed;
                message = "Payment successful! Your tickets are confirmed.";
            }
            else
            {
                if (booking.Status == BookingStatus.PendingPayment)
                {
                    await db.SeatReservations
                        .Where(r => r.BookingId == booking.Id && r.Status == ReservationStatus.Held)
                        .ExecuteDeleteAsync(cancellationToken);
                    booking.Status = BookingStatus.Expired;
                    booking.CancellationReason = "Seats could not be confirmed after payment";
                }

                refundRequested = RequestRefund(payment, payment.Amount, now);
                outcome = PaymentOutcome.Refunded;
                message = "Sorry, we couldn't confirm your seats (the hold expired or the seats were taken). The full amount is being refunded.";
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Payment {GatewayPaymentId} for booking {Reference}: {Outcome}", gatewayPayment.Id, reference, outcome);

        if (refundRequested)
        {
            await refunds.TryRefundAsync(paymentId, cancellationToken);
        }

        if (outcome == PaymentOutcome.Confirmed)
        {
            await notifier.QueueBookingConfirmedAsync(bookingId, cancellationToken);
        }

        return new PaymentResult(outcome, reference, message);
    }

    /// <summary>Marks this booking's seats as booked. Must run inside the show transaction.</summary>
    private async Task<bool> TryBookSeatsAsync(Booking booking, DateTime now, CancellationToken cancellationToken)
    {
        var seatIds = booking.Seats.Select(s => s.SeatId).ToList();
        var stillHeld = await db.SeatReservations
            .CountAsync(r => r.BookingId == booking.Id && r.Status == ReservationStatus.Held, cancellationToken);

        if (stillHeld == seatIds.Count)
        {
            // We hold the show lock, so nobody can take these seats from under us now.
            await db.SeatReservations
                .Where(r => r.BookingId == booking.Id && r.Status == ReservationStatus.Held)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, ReservationStatus.Booked)
                    .SetProperty(r => r.HeldUntil, (DateTime?)null), cancellationToken);
            return true;
        }

        // The hold (or part of it) is gone: take the seats again if nobody else has them.
        await db.SeatReservations.Where(r => r.BookingId == booking.Id).ExecuteDeleteAsync(cancellationToken);
        await db.SeatReservations
            .Where(r => r.ShowId == booking.ShowId && seatIds.Contains(r.SeatId) && r.Status == ReservationStatus.Held && r.HeldUntil < now)
            .ExecuteDeleteAsync(cancellationToken);
        if (await db.SeatReservations.AnyAsync(r => r.ShowId == booking.ShowId && seatIds.Contains(r.SeatId), cancellationToken))
        {
            return false;
        }

        db.SeatReservations.AddRange(seatIds.Select(seatId => new SeatReservation
        {
            ShowId = booking.ShowId,
            SeatId = seatId,
            BookingId = booking.Id,
            Status = ReservationStatus.Booked,
        }));
        return true;
    }

    /// <summary>Background sweep: asks the gateway about orders whose browser callback never arrived.</summary>
    public async Task ReconcilePendingAsync(CancellationToken cancellationToken)
    {
        var due = clock.Now - ReconcileAfter;
        var candidates = await db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Created && p.CreatedAt <= due && p.Provider == gateway.Name)
            .OrderBy(p => p.CreatedAt)
            .Select(p => p.Id)
            .Take(50)
            .ToListAsync(cancellationToken);

        foreach (var paymentId in candidates)
        {
            await ReconcileAsync(paymentId, cancellationToken);
        }
    }

    /// <summary>Checks one order with the gateway and settles it if it was paid. Also used by the admin "check status" button.</summary>
    public async Task<PaymentResult?> ReconcileAsync(int paymentId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);
        if (payment is null || payment.Status != PaymentStatus.Created || payment.Provider != gateway.Name)
        {
            return null;
        }

        var abandoned = payment.CreatedAt <= clock.Now - AbandonAfter;
        if (payment.RazorpayOrderId is null)
        {
            // Order creation never completed.
            if (abandoned)
            {
                await MarkAbandonedAsync(payment.Id, payment.LastError, cancellationToken);
            }

            return null;
        }

        IReadOnlyList<GatewayPayment> attempts;
        try
        {
            attempts = await gateway.FetchOrderPaymentsAsync(payment.RazorpayOrderId, cancellationToken);
        }
        catch (PaymentGatewayException ex)
        {
            await RecordErrorAsync(payment.Id, ex.Message, cancellationToken);
            return null;
        }

        var paid = attempts.FirstOrDefault(a => a.Status is "captured" or "authorized");
        if (paid is not null)
        {
            return await ProcessAsync(payment.Id, paid.Id, signature: null, cancellationToken);
        }

        var lastFailure = attempts.LastOrDefault(a => a.Status == "failed")?.ErrorDescription;
        if (abandoned)
        {
            await MarkAbandonedAsync(payment.Id, lastFailure ?? payment.LastError, cancellationToken);
        }
        else if (lastFailure is not null)
        {
            await RecordErrorAsync(payment.Id, lastFailure, cancellationToken);
        }

        return null;
    }

    /// <summary>Stores the reason the customer's last attempt on this order failed (reported by checkout.js).</summary>
    public Task RecordErrorAsync(int paymentId, string message, CancellationToken cancellationToken)
    {
        var error = Text.Truncate(message, 500);
        return db.Payments
            .Where(p => p.Id == paymentId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.LastError, error), cancellationToken);
    }

    private Task MarkAbandonedAsync(int paymentId, string? lastError, CancellationToken cancellationToken)
    {
        var error = Text.Truncate(lastError, 500);
        return db.Payments
            .Where(p => p.Id == paymentId && p.Status == PaymentStatus.Created)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, PaymentStatus.Abandoned)
                .SetProperty(p => p.LastError, error), cancellationToken);
    }

    /// <summary>Queues a refund to be sent after the transaction commits (outbox). Returns false for amounts below ₹1.</summary>
    internal static bool RequestRefund(Payment payment, decimal amount, DateTime now)
    {
        if (amount < 1m)
        {
            return false;
        }

        payment.RefundStatus = RefundStatus.Pending;
        payment.RefundAmount = amount;
        payment.RefundRequestedAt = now;
        payment.RefundError = null;
        return true;
    }
}
