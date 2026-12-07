using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Options;
using BookMyMovie.Web.Services.Payments;
using BookMyMovie.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookMyMovie.Web.Services;

/// <summary>Everything the browser needs to open the Razorpay checkout for one order.</summary>
public sealed record CheckoutOrder(
    string Provider,
    string? Key,
    string OrderId,
    long Amount,
    string Currency,
    string Name,
    string Description,
    CheckoutPrefill Prefill,
    string ThemeColor,
    int TimeoutSeconds);

public sealed record CheckoutPrefill(string Name, string Email, string? Contact);

public sealed record CreateOrderResult(CheckoutOrder? Order, string? Error, bool ReloadPage = false)
{
    public static CreateOrderResult Fail(string error, bool reloadPage = false) => new(null, error, reloadPage);
}

public sealed class CheckoutService(
    AppDbContext db,
    IAppClock clock,
    CouponService coupons,
    IPaymentGateway gateway,
    IOptions<RazorpayOptions> razorpayOptions,
    ILogger<CheckoutService> logger)
{
    /// <summary>Checkout refuses to open with less time than this left on the hold.</summary>
    public const int MinimumSecondsToPay = 60;

    public async Task<CheckoutViewModel?> GetCheckoutAsync(string reference, string userId, CancellationToken cancellationToken)
    {
        var booking = await db.Bookings.AsNoTracking()
            .Include(b => b.Show).ThenInclude(s => s.Movie)
            .Include(b => b.Show).ThenInclude(s => s.Screen).ThenInclude(s => s.Theatre)
            .Include(b => b.Seats)
            .Include(b => b.Coupon)
            .AsSplitQuery()
            .FirstOrDefaultAsync(b => b.BookingReference == reference && b.UserId == userId, cancellationToken);
        if (booking is null)
        {
            return null;
        }

        var lastError = await db.Payments.AsNoTracking()
            .Where(p => p.BookingId == booking.Id && p.LastError != null)
            .OrderByDescending(p => p.Id)
            .Select(p => p.LastError)
            .FirstOrDefaultAsync(cancellationToken);

        var remaining = (int)Math.Max(0, (booking.ExpiresAt - clock.Now).TotalSeconds);
        return new CheckoutViewModel
        {
            Reference = booking.BookingReference,
            Status = booking.Status,
            ShowId = booking.ShowId,
            MovieId = booking.Show.MovieId,
            MovieTitle = booking.Show.Movie.Title,
            Certificate = booking.Show.Movie.Certificate,
            Language = booking.Show.Movie.Language,
            PosterPath = booking.Show.Movie.PosterPath,
            BackdropPath = booking.Show.Movie.BackdropPath,
            TheatreName = booking.Show.Screen.Theatre.Name,
            TheatreAddress = booking.Show.Screen.Theatre.Address,
            ScreenName = booking.Show.Screen.Name,
            StartTime = booking.Show.StartTime,
            SeatLabels = booking.Seats.Select(s => s.SeatLabel).ToList(),
            PriceLines = BookingService.BuildPriceLines(booking.Seats),
            SubTotal = booking.SubTotal,
            DiscountAmount = booking.DiscountAmount,
            ConvenienceFee = booking.ConvenienceFee,
            TotalAmount = booking.TotalAmount,
            CouponCode = booking.Coupon?.Code,
            CouponDescription = booking.Coupon?.Description,
            Offers = booking.Status == BookingStatus.PendingPayment ? await coupons.GetOffersAsync(cancellationToken) : [],
            ExpiresAt = booking.ExpiresAt,
            RemainingSeconds = remaining,
            Provider = gateway.Name,
            GatewayConfigured = gateway.IsConfigured,
            LastPaymentError = lastError,
        };
    }

    public async Task<(bool Succeeded, string Message)> ApplyCouponAsync(
        string reference, string userId, string code, CancellationToken cancellationToken)
    {
        var booking = await LoadPendingAsync(reference, userId, cancellationToken);
        if (booking is null)
        {
            return (false, "This booking is no longer awaiting payment.");
        }

        var evaluation = await coupons.EvaluateAsync(code, userId, booking.SubTotal, cancellationToken);
        if (!evaluation.IsValid)
        {
            return (false, evaluation.Error!);
        }

        booking.CouponId = evaluation.Coupon!.Id;
        booking.DiscountAmount = evaluation.Discount;
        booking.RecalculateTotal();
        await db.SaveChangesAsync(cancellationToken);
        return (true, $"Coupon {evaluation.Coupon.Code} applied — you save {Formats.Inr(evaluation.Discount)}.");
    }

    public async Task<bool> RemoveCouponAsync(string reference, string userId, CancellationToken cancellationToken)
    {
        var booking = await LoadPendingAsync(reference, userId, cancellationToken);
        if (booking is null || booking.CouponId is null)
        {
            return false;
        }

        booking.CouponId = null;
        booking.DiscountAmount = 0m;
        booking.RecalculateTotal();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Creates a fresh gateway order for the booking's current total (one order per "Pay" click).</summary>
    public async Task<CreateOrderResult> CreateOrderAsync(string reference, string userId, CancellationToken cancellationToken)
    {
        var booking = await db.Bookings
            .Include(b => b.User)
            .Include(b => b.Show).ThenInclude(s => s.Movie)
            .Include(b => b.Seats)
            .Include(b => b.Coupon)
            .FirstOrDefaultAsync(b => b.BookingReference == reference && b.UserId == userId, cancellationToken);
        if (booking is null || booking.Status != BookingStatus.PendingPayment)
        {
            return CreateOrderResult.Fail("This booking is no longer awaiting payment.", reloadPage: true);
        }

        var now = clock.Now;
        var remaining = (int)(booking.ExpiresAt - now).TotalSeconds;
        if (remaining < MinimumSecondsToPay)
        {
            return CreateOrderResult.Fail("Less than a minute is left on your seat hold. Please select your seats again.", reloadPage: true);
        }

        if (!gateway.IsConfigured)
        {
            return CreateOrderResult.Fail("Online payment is not configured yet. Please add the Razorpay test keys.");
        }

        if (booking.Coupon is not null)
        {
            var evaluation = await coupons.EvaluateAsync(booking.Coupon.Code, userId, booking.SubTotal, cancellationToken);
            var discount = evaluation.IsValid ? evaluation.Discount : 0m;
            if (!evaluation.IsValid || discount != booking.DiscountAmount)
            {
                if (!evaluation.IsValid)
                {
                    booking.CouponId = null;
                }

                booking.DiscountAmount = discount;
                booking.RecalculateTotal();
                await db.SaveChangesAsync(cancellationToken);
                return CreateOrderResult.Fail(
                    evaluation.IsValid
                        ? "Your discount has changed. Please review the updated total."
                        : $"Coupon removed: {evaluation.Error} Please review the updated total.",
                    reloadPage: true);
            }
        }

        var payment = new Payment
        {
            BookingId = booking.Id,
            Provider = gateway.Name,
            Amount = booking.TotalAmount,
            Status = PaymentStatus.Created,
            CreatedAt = now,
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var notes = new Dictionary<string, string>
            {
                ["booking_reference"] = booking.BookingReference,
                ["show_id"] = booking.ShowId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            var order = await gateway.CreateOrderAsync(
                Money.ToPaise(booking.TotalAmount), "INR", $"{booking.BookingReference}-P{payment.Id}", notes, cancellationToken);
            payment.RazorpayOrderId = order.Id;
            await db.SaveChangesAsync(cancellationToken);

            var settings = razorpayOptions.Value;
            var tickets = booking.Seats.Count == 1 ? "1 ticket" : $"{booking.Seats.Count} tickets";
            return new CreateOrderResult(
                new CheckoutOrder(
                    gateway.Name,
                    gateway.PublicKey,
                    order.Id,
                    order.Amount,
                    order.Currency,
                    settings.MerchantName,
                    $"{tickets} · {booking.Show.Movie.Title}",
                    new CheckoutPrefill(booking.User.FullName, booking.User.Email ?? string.Empty, FormatContact(booking.User.PhoneNumber)),
                    settings.ThemeColor,
                    Math.Max(MinimumSecondsToPay - 30, remaining - 30)),
                null);
        }
        catch (PaymentGatewayException ex)
        {
            payment.Status = PaymentStatus.Abandoned;
            payment.LastError = Text.Truncate(ex.Message, 500);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogWarning("Could not create a payment order for booking {Reference}: {Error}", booking.BookingReference, ex.Message);
            return CreateOrderResult.Fail($"Could not start the payment: {ex.Message}");
        }
    }

    private Task<Booking?> LoadPendingAsync(string reference, string userId, CancellationToken cancellationToken) =>
        db.Bookings.FirstOrDefaultAsync(
            b => b.BookingReference == reference && b.UserId == userId && b.Status == BookingStatus.PendingPayment,
            cancellationToken);

    /// <summary>Razorpay prefill wants the number with the country code.</summary>
    private static string? FormatContact(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length == 10 ? "+91" + digits : phone.StartsWith('+') ? phone : "+" + digits;
    }
}
