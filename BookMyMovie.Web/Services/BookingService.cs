using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Options;
using BookMyMovie.Web.Services.Email;
using BookMyMovie.Web.Services.Payments;
using BookMyMovie.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookMyMovie.Web.Services;

/// <summary>Ticket and "My bookings" queries, plus customer and admin cancellations.</summary>
public sealed class BookingService(
    AppDbContext db,
    IAppClock clock,
    IOptions<BookingOptions> options,
    TicketService tickets,
    RefundService refunds,
    BookingNotifier notifier,
    ILogger<BookingService> logger)
{
    public async Task<TicketViewModel?> GetTicketAsync(string reference, string? userId, CancellationToken cancellationToken)
    {
        var query = db.Bookings.AsNoTracking()
            .Include(b => b.User)
            .Include(b => b.Show).ThenInclude(s => s.Movie)
            .Include(b => b.Show).ThenInclude(s => s.Screen).ThenInclude(s => s.Theatre)
            .Include(b => b.Seats).ThenInclude(s => s.Seat)
            .Include(b => b.Payments)
            .Include(b => b.Coupon)
            .AsSplitQuery()
            .Where(b => b.BookingReference == reference);

        // A null user id means an admin is looking; customers only ever see their own bookings.
        if (userId is not null)
        {
            query = query.Where(b => b.UserId == userId);
        }

        var booking = await query.FirstOrDefaultAsync(cancellationToken);
        if (booking is null)
        {
            return null;
        }

        var now = clock.Now;
        var canCancel = CanCustomerCancel(booking, now);
        var confirmedPayment = booking.Payments.FirstOrDefault(p => p.Status == PaymentStatus.Captured && p.RefundStatus == RefundStatus.None);

        return new TicketViewModel
        {
            Reference = booking.BookingReference,
            Status = booking.Status,
            ShowId = booking.ShowId,
            MovieId = booking.Show.MovieId,
            MovieTitle = booking.Show.Movie.Title,
            Certificate = booking.Show.Movie.Certificate,
            Language = booking.Show.Movie.Language,
            DurationMinutes = booking.Show.Movie.DurationMinutes,
            PosterPath = booking.Show.Movie.PosterPath,
            BackdropPath = booking.Show.Movie.BackdropPath,
            TheatreName = booking.Show.Screen.Theatre.Name,
            TheatreAddress = booking.Show.Screen.Theatre.Address,
            ScreenName = booking.Show.Screen.Name,
            StartTime = booking.Show.StartTime,
            ShowCancelled = booking.Show.IsCancelled,
            SeatLabels = booking.Seats.OrderBy(s => s.Seat.Row).ThenBy(s => s.Seat.Number).Select(s => s.SeatLabel).ToList(),
            PriceLines = BuildPriceLines(booking.Seats),
            SubTotal = booking.SubTotal,
            DiscountAmount = booking.DiscountAmount,
            ConvenienceFee = booking.ConvenienceFee,
            TotalAmount = booking.TotalAmount,
            CouponCode = booking.Coupon?.Code,
            CustomerName = booking.User.FullName,
            CustomerEmail = booking.User.Email ?? string.Empty,
            CreatedAt = booking.CreatedAt,
            ConfirmedAt = booking.ConfirmedAt,
            CancelledAt = booking.CancelledAt,
            CancellationReason = booking.CancellationReason,
            CheckedInAt = booking.CheckedInAt,
            QrCodeDataUri = booking.Status == BookingStatus.Confirmed ? tickets.CreateQrDataUri(booking.BookingReference) : null,
            CanCancel = canCancel,
            CancellationRefund = canCancel && confirmedPayment is not null ? CustomerRefundAmount(booking, confirmedPayment) : 0m,
            CancellationCutoffHours = options.Value.CancellationCutoffHours,
            Payments = booking.Payments.OrderBy(p => p.Id).Select(ToPaymentLine).ToList(),
        };
    }

    public async Task<MyBookingsViewModel> GetMyBookingsAsync(string userId, CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var rows = await db.Bookings.AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .Take(100)
            .Select(b => new
            {
                b.BookingReference,
                b.Status,
                b.Show.MovieId,
                b.Show.Movie.Title,
                b.Show.Movie.PosterPath,
                TheatreName = b.Show.Screen.Theatre.Name,
                ScreenName = b.Show.Screen.Name,
                b.Show.StartTime,
                b.Show.IsCancelled,
                Seats = b.Seats.Select(s => s.SeatLabel).ToList(),
                b.TotalAmount,
                b.ExpiresAt,
                Refunded = b.Payments.Where(p => p.RefundStatus != RefundStatus.None).Sum(p => (decimal?)p.RefundAmount) ?? 0m,
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => new MyBookingItemViewModel(
                r.BookingReference, r.Status, r.MovieId, r.Title, r.PosterPath, r.TheatreName, r.ScreenName, r.StartTime,
                string.Join(", ", r.Seats), r.Seats.Count, r.TotalAmount, r.ExpiresAt, r.IsCancelled, r.Refunded))
            .ToList();

        return new MyBookingsViewModel
        {
            AwaitingPayment = items.Where(i => i.Status == BookingStatus.PendingPayment && i.ExpiresAt > now).ToList(),
            Upcoming = items.Where(i => i.Status == BookingStatus.Confirmed && i.StartTime > now).OrderBy(i => i.StartTime).ToList(),
            Past = items.Where(i => i.Status == BookingStatus.Confirmed && i.StartTime <= now).OrderByDescending(i => i.StartTime).ToList(),
            // Abandoned seat holds are noise in a booking history; keep cancellations and anything that involved a refund.
            CancelledOrExpired = items
                .Where(i => i.Status == BookingStatus.Cancelled || (i.Status == BookingStatus.Expired && i.RefundedAmount > 0))
                .ToList(),
        };
    }

    public bool CanCustomerCancel(Booking booking, DateTime now) =>
        booking.Status == BookingStatus.Confirmed
        && !booking.Show.IsCancelled
        && booking.CheckedInAt is null
        && booking.Show.StartTime - now >= TimeSpan.FromHours(options.Value.CancellationCutoffHours);

    /// <summary>Customer cancellations refund what was paid except the (non-refundable) convenience fee.</summary>
    private static decimal CustomerRefundAmount(Booking booking, Payment payment) =>
        Math.Max(0m, payment.Amount - booking.ConvenienceFee);

    public async Task<(bool Succeeded, string Message)> CancelByCustomerAsync(
        string userId, string reference, CancellationToken cancellationToken)
    {
        var info = await db.Bookings.AsNoTracking()
            .Where(b => b.BookingReference == reference && b.UserId == userId)
            .Select(b => new { b.Id, b.ShowId })
            .FirstOrDefaultAsync(cancellationToken);
        if (info is null)
        {
            return (false, "Booking not found.");
        }

        int? refundPaymentId = null;
        var refundAmount = 0m;

        await using (var transaction = await db.BeginShowTransactionAsync(info.ShowId, cancellationToken))
        {
            var booking = await db.Bookings
                .Include(b => b.Show)
                .Include(b => b.Payments)
                .FirstAsync(b => b.Id == info.Id, cancellationToken);
            var now = clock.Now;
            if (!CanCustomerCancel(booking, now))
            {
                return (false, booking.Status == BookingStatus.Confirmed
                    ? $"Bookings can be cancelled until {options.Value.CancellationCutoffHours} hours before the show."
                    : "Only confirmed bookings can be cancelled.");
            }

            await db.SeatReservations.Where(r => r.BookingId == booking.Id).ExecuteDeleteAsync(cancellationToken);
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledAt = now;
            booking.CancellationReason = "Cancelled by customer";

            var payment = booking.Payments.FirstOrDefault(p => p.Status == PaymentStatus.Captured && p.RefundStatus == RefundStatus.None);
            if (payment is not null && PaymentProcessor.RequestRefund(payment, CustomerRefundAmount(booking, payment), now))
            {
                refundPaymentId = payment.Id;
                refundAmount = payment.RefundAmount;
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Booking {Reference} cancelled by customer (refund {Amount})", reference, refundAmount);
        if (refundPaymentId is int paymentId)
        {
            await refunds.TryRefundAsync(paymentId, cancellationToken);
        }

        await notifier.QueueBookingCancelledAsync(info.Id, refundAmount, cancellationToken);
        return (true, refundAmount > 0
            ? $"Booking cancelled. A refund of {Formats.Inr(refundAmount)} has been initiated."
            : "Booking cancelled.");
    }

    /// <summary>
    /// Admin cancels a show: every confirmed booking is cancelled with a full refund (sent by the
    /// background job) and its customer is emailed; unpaid holds simply expire.
    /// </summary>
    public async Task<(bool Succeeded, string Message)> CancelShowAsync(int showId, string reason, CancellationToken cancellationToken)
    {
        var notify = new List<(int BookingId, decimal Refund)>();

        await using (var transaction = await db.BeginShowTransactionAsync(showId, cancellationToken))
        {
            var show = await db.Shows.FirstOrDefaultAsync(s => s.Id == showId, cancellationToken);
            if (show is null)
            {
                return (false, "Show not found.");
            }

            if (show.IsCancelled)
            {
                return (false, "This show is already cancelled.");
            }

            var now = clock.Now;
            show.IsCancelled = true;
            show.CancelledAt = now;
            show.CancellationReason = Text.Truncate(reason, 250);

            var bookings = await db.Bookings
                .Include(b => b.Payments)
                .Where(b => b.ShowId == showId && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.PendingPayment))
                .ToListAsync(cancellationToken);

            foreach (var booking in bookings)
            {
                var refund = 0m;
                foreach (var payment in booking.Payments.Where(p => p.Status == PaymentStatus.Captured && p.RefundStatus == RefundStatus.None))
                {
                    if (PaymentProcessor.RequestRefund(payment, payment.Amount, now))
                    {
                        refund += payment.Amount;
                    }
                }

                if (booking.Status == BookingStatus.Confirmed)
                {
                    booking.Status = BookingStatus.Cancelled;
                    booking.CancelledAt = now;
                    booking.CancellationReason = Text.Truncate($"Show cancelled: {reason}", 250);
                    notify.Add((booking.Id, refund));
                }
                else
                {
                    booking.Status = BookingStatus.Expired;
                    booking.CancellationReason = "Show cancelled";
                }
            }

            await db.SeatReservations.Where(r => r.ShowId == showId).ExecuteDeleteAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var (bookingId, refund) in notify)
        {
            await notifier.QueueShowCancelledAsync(bookingId, refund, cancellationToken);
        }

        logger.LogWarning("Show {ShowId} cancelled ({Reason}); {Count} bookings cancelled", showId, reason, notify.Count);
        return (true, notify.Count == 0
            ? "Show cancelled. It had no confirmed bookings."
            : $"Show cancelled. {notify.Count} booking(s) were cancelled and full refunds are being processed.");
    }

    internal static IReadOnlyList<PriceLineViewModel> BuildPriceLines(IEnumerable<BookingSeat> seats) =>
        seats
            .GroupBy(s => (s.Category, s.Price))
            .OrderByDescending(g => g.Key.Price)
            .Select(g => new PriceLineViewModel(SeatLayout.DisplayName(g.Key.Category), g.Count(), g.Key.Price))
            .ToList();

    internal static PaymentLineViewModel ToPaymentLine(Payment p) => new(
        p.Id, p.Provider, p.RazorpayOrderId, p.RazorpayPaymentId, p.Amount, p.Status, p.Method, p.CreatedAt, p.CapturedAt,
        p.RefundStatus, p.RefundAmount, p.RazorpayRefundId, p.RefundedAt, p.LastError, p.RefundError, p.RefundAttempts);
}
