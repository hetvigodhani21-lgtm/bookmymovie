using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

/// <summary>Entry-gate check: paste or scan a ticket QR payload (or type a booking ID) and admit the customer.</summary>
public class TicketsController(AppDbContext db, TicketService tickets, BookingService bookings, IAppClock clock) : AdminControllerBase
{
    public async Task<IActionResult> Verify(string? code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return View(new TicketVerifyViewModel());
        }

        if (!tickets.TryParse(code, out var reference, out var signatureValid))
        {
            return View(new TicketVerifyViewModel { Code = code, Error = "That doesn't look like a BookMyMovie ticket." });
        }

        var ticket = await bookings.GetTicketAsync(reference, userId: null, cancellationToken);
        return View(new TicketVerifyViewModel
        {
            Code = code,
            SignatureValid = signatureValid,
            Ticket = ticket,
            Error = ticket is null ? $"No booking found with ID {reference}." : null,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Admit(string reference, string? code, CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var admitted = await db.Bookings
            .Where(b => b.BookingReference == reference && b.Status == BookingStatus.Confirmed && b.CheckedInAt == null && !b.Show.IsCancelled)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.CheckedInAt, now), cancellationToken);

        if (admitted == 1) Success($"Booking {reference} admitted.");
        else Error($"Booking {reference} can't be admitted: it is not a valid confirmed ticket, or it was already used.");

        return RedirectToAction(nameof(Verify), new { code = code ?? reference });
    }
}
