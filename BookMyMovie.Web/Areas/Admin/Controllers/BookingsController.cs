using System.Linq.Expressions;
using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.Services.Payments;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class BookingsController(
    AppDbContext db,
    BookingService bookings,
    RefundService refunds,
    PaymentProcessor processor) : AdminControllerBase
{
    internal static readonly Expression<Func<Booking, BookingRow>> ToRow = b => new BookingRow(
        b.BookingReference,
        b.User.FullName,
        b.User.Email ?? string.Empty,
        b.Show.Movie.Title,
        b.Show.Screen.Theatre.Name,
        b.Show.StartTime,
        b.Seats.Count,
        b.TotalAmount,
        b.Status,
        b.CreatedAt,
        b.Payments.Any(p => p.RefundStatus == RefundStatus.Failed || p.RefundStatus == RefundStatus.Pending));

    public async Task<IActionResult> Index(
        string? q, BookingStatus? status, DateTime? from, DateTime? to, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = db.Bookings.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(b => b.BookingReference == term.ToUpper() || b.User.Email!.Contains(term) || b.User.FullName.Contains(term));
        }

        if (status is not null) query = query.Where(b => b.Status == status);
        if (from is not null) query = query.Where(b => b.CreatedAt >= from.Value.Date);
        if (to is not null) query = query.Where(b => b.CreatedAt < to.Value.Date.AddDays(1));

        var result = await query
            .OrderByDescending(b => b.CreatedAt)
            .Select(ToRow)
            .ToPagedResultAsync(page, PageSize, cancellationToken);

        return View(new BookingListViewModel { Bookings = result, Query = q, Status = status, From = from, To = to });
    }

    public async Task<IActionResult> Details(string id, CancellationToken cancellationToken)
    {
        var ticket = await bookings.GetTicketAsync(id, userId: null, cancellationToken);
        return ticket is null ? NotFound() : View(ticket);
    }

    [HttpPost]
    public async Task<IActionResult> RetryRefund(int paymentId, string reference, CancellationToken cancellationToken)
    {
        var refunded = await refunds.TryRefundAsync(paymentId, cancellationToken);
        if (refunded)
        {
            Success("Refund sent to the payment gateway.");
        }
        else
        {
            var error = await db.Payments.Where(p => p.Id == paymentId).Select(p => p.RefundError).FirstOrDefaultAsync(cancellationToken);
            Error($"The refund could not be sent{(error is null ? "." : $": {error}")}");
        }

        return RedirectToAction(nameof(Details), new { id = reference });
    }

    [HttpPost]
    public async Task<IActionResult> CheckPayment(int paymentId, string reference, CancellationToken cancellationToken)
    {
        var result = await processor.ReconcileAsync(paymentId, cancellationToken);
        if (result is null)
        {
            Error("No successful payment was found for this order yet.");
        }
        else if (result.Succeeded)
        {
            Success(result.Message);
        }
        else
        {
            Error(result.Message);
        }

        return RedirectToAction(nameof(Details), new { id = reference });
    }
}
