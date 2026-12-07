using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BookMyMovie.Web.Controllers;

/// <summary>Seat holds, checkout, tickets and the customer's booking history. Every query is scoped to the signed-in user.</summary>
[Authorize]
[Route("bookings")]
public class BookingsController(
    SeatReservationService seats,
    CheckoutService checkout,
    BookingService bookings) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await bookings.GetMyBookingsAsync(User.GetRequiredUserId(), cancellationToken));

    [HttpPost("hold")]
    [EnableRateLimiting(RateLimitPolicies.Booking)]
    public async Task<IActionResult> Hold(int showId, [FromForm] List<int> seatIds, CancellationToken cancellationToken)
    {
        var result = await seats.HoldAsync(User.GetRequiredUserId(), showId, seatIds, cancellationToken);
        if (!result.Succeeded)
        {
            TempData[Flash.Error] = result.Error;
            return RedirectToAction("Seats", "Shows", new { id = showId });
        }

        return RedirectToAction(nameof(Checkout), new { reference = result.BookingReference });
    }

    [HttpGet("{reference}/checkout")]
    public async Task<IActionResult> Checkout(string reference, CancellationToken cancellationToken)
    {
        var model = await checkout.GetCheckoutAsync(reference, User.GetRequiredUserId(), cancellationToken);
        if (model is null)
        {
            return NotFound();
        }

        return model.Status == BookingStatus.Confirmed ? RedirectToAction(nameof(Ticket), new { reference }) : View(model);
    }

    [HttpPost("{reference}/coupon")]
    public async Task<IActionResult> ApplyCoupon(string reference, string? code, CancellationToken cancellationToken)
    {
        var (succeeded, message) = await checkout.ApplyCouponAsync(reference, User.GetRequiredUserId(), code ?? string.Empty, cancellationToken);
        TempData[succeeded ? Flash.Success : Flash.Error] = message;
        return RedirectToAction(nameof(Checkout), new { reference });
    }

    [HttpPost("{reference}/coupon/remove")]
    public async Task<IActionResult> RemoveCoupon(string reference, CancellationToken cancellationToken)
    {
        if (await checkout.RemoveCouponAsync(reference, User.GetRequiredUserId(), cancellationToken))
        {
            TempData[Flash.Success] = "Coupon removed.";
        }

        return RedirectToAction(nameof(Checkout), new { reference });
    }

    [HttpPost("{reference}/release")]
    public async Task<IActionResult> Release(string reference, CancellationToken cancellationToken)
    {
        var showId = await seats.ReleaseAsync(User.GetRequiredUserId(), reference, cancellationToken);
        return showId is null ? NotFound() : RedirectToAction("Seats", "Shows", new { id = showId });
    }

    /// <summary>AJAX: creates a payment order and returns the options for the Razorpay checkout.</summary>
    [HttpPost("{reference}/order")]
    [EnableRateLimiting(RateLimitPolicies.Booking)]
    public async Task<IActionResult> CreateOrder(string reference, CancellationToken cancellationToken)
    {
        var result = await checkout.CreateOrderAsync(reference, User.GetRequiredUserId(), cancellationToken);
        return result.Order is null
            ? Conflict(new { error = result.Error, reload = result.ReloadPage })
            : Ok(result.Order);
    }

    [HttpGet("{reference}")]
    public async Task<IActionResult> Ticket(string reference, CancellationToken cancellationToken)
    {
        var model = await bookings.GetTicketAsync(reference, User.GetRequiredUserId(), cancellationToken);
        if (model is null)
        {
            return NotFound();
        }

        return model.Status == BookingStatus.PendingPayment ? RedirectToAction(nameof(Checkout), new { reference }) : View(model);
    }

    [HttpPost("{reference}/cancel")]
    public async Task<IActionResult> Cancel(string reference, CancellationToken cancellationToken)
    {
        var (succeeded, message) = await bookings.CancelByCustomerAsync(User.GetRequiredUserId(), reference, cancellationToken);
        TempData[succeeded ? Flash.Success : Flash.Error] = message;
        return RedirectToAction(nameof(Ticket), new { reference });
    }
}
