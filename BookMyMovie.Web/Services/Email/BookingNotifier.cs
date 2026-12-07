using BookMyMovie.Web.Data;
using BookMyMovie.Web.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookMyMovie.Web.Services.Email;

/// <summary>Builds booking emails from the database and puts them on the email queue.</summary>
public sealed class BookingNotifier(
    AppDbContext db,
    EmailQueue queue,
    TicketService tickets,
    IOptions<AppOptions> appOptions,
    ILogger<BookingNotifier> logger)
{
    public async Task QueueBookingConfirmedAsync(int bookingId, CancellationToken cancellationToken)
    {
        var model = await LoadAsync(bookingId, cancellationToken);
        if (model is null)
        {
            return;
        }

        var contentId = $"ticket-{model.Reference.ToLowerInvariant()}@bookmymovie.local";
        var (subject, html, text) = EmailTemplates.BookingConfirmed(model, contentId, Url($"/bookings/{model.Reference}"));
        var qr = new EmailInlineImage(contentId, $"{model.Reference}.png", "image/png", tickets.CreateQrPng(model.Reference));
        queue.Enqueue(new EmailMessage(model.CustomerEmail, model.CustomerName, subject, html, text, [qr]));
    }

    public async Task QueueBookingCancelledAsync(int bookingId, decimal refundAmount, CancellationToken cancellationToken)
    {
        var model = await LoadAsync(bookingId, cancellationToken);
        if (model is null)
        {
            return;
        }

        var (subject, html, text) = EmailTemplates.BookingCancelled(model, refundAmount, Url("/bookings"));
        queue.Enqueue(new EmailMessage(model.CustomerEmail, model.CustomerName, subject, html, text, []));
    }

    public async Task QueueShowCancelledAsync(int bookingId, decimal refundAmount, CancellationToken cancellationToken)
    {
        var model = await LoadAsync(bookingId, cancellationToken);
        if (model is null)
        {
            return;
        }

        var (subject, html, text) = EmailTemplates.ShowCancelled(model, refundAmount, Url("/"));
        queue.Enqueue(new EmailMessage(model.CustomerEmail, model.CustomerName, subject, html, text, []));
    }

    private string Url(string path) => appOptions.Value.PublicBaseUrl.TrimEnd('/') + path;

    private async Task<BookingEmailModel?> LoadAsync(int bookingId, CancellationToken cancellationToken)
    {
        var booking = await db.Bookings.AsNoTracking()
            .Where(b => b.Id == bookingId)
            .Select(b => new
            {
                b.BookingReference,
                Email = b.User.Email,
                b.User.FullName,
                b.Show.Movie.Title,
                b.Show.Movie.Certificate,
                b.Show.Movie.Language,
                TheatreName = b.Show.Screen.Theatre.Name,
                TheatreAddress = b.Show.Screen.Theatre.Address,
                ScreenName = b.Show.Screen.Name,
                b.Show.StartTime,
                b.SubTotal,
                b.DiscountAmount,
                b.ConvenienceFee,
                b.TotalAmount,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (booking?.Email is null)
        {
            logger.LogWarning("Booking {BookingId} has no customer email; notification skipped", bookingId);
            return null;
        }

        var seats = await db.BookingSeats.AsNoTracking()
            .Where(s => s.BookingId == bookingId)
            .OrderBy(s => s.Seat.Row).ThenBy(s => s.Seat.Number)
            .Select(s => s.SeatLabel)
            .ToListAsync(cancellationToken);

        return new BookingEmailModel(
            booking.BookingReference,
            booking.Email,
            booking.FullName,
            booking.Title,
            booking.Certificate,
            booking.Language,
            booking.TheatreName,
            booking.TheatreAddress,
            booking.ScreenName,
            booking.StartTime,
            seats,
            booking.SubTotal,
            booking.DiscountAmount,
            booking.ConvenienceFee,
            booking.TotalAmount);
    }
}
