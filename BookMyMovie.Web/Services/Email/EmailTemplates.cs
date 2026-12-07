using System.Text;
using System.Text.Encodings.Web;

namespace BookMyMovie.Web.Services.Email;

public sealed record BookingEmailModel(
    string Reference,
    string CustomerEmail,
    string CustomerName,
    string MovieTitle,
    string Certificate,
    string Language,
    string TheatreName,
    string TheatreAddress,
    string ScreenName,
    DateTime StartTime,
    IReadOnlyList<string> Seats,
    decimal SubTotal,
    decimal DiscountAmount,
    decimal ConvenienceFee,
    decimal TotalAmount);

/// <summary>Plain, inline-styled HTML that renders consistently in mail clients.</summary>
public static class EmailTemplates
{
    private const string Brand = "#f84464";

    public static (string Subject, string Html, string Text) BookingConfirmed(BookingEmailModel m, string qrContentId, string ticketUrl)
    {
        var subject = $"Your tickets for {m.MovieTitle} · {m.Reference}";
        var rows = new StringBuilder()
            .Append(Row("Booking ID", m.Reference))
            .Append(Row("When", Formats.DateAndTime(m.StartTime)))
            .Append(Row("Where", $"{m.TheatreName}, {m.ScreenName}"))
            .Append(Row("Seats", string.Join(", ", m.Seats)))
            .Append(Row("Tickets", Formats.Inr(m.SubTotal)));
        if (m.DiscountAmount > 0) rows.Append(Row("Discount", "− " + Formats.Inr(m.DiscountAmount)));
        rows.Append(Row("Convenience fee", Formats.Inr(m.ConvenienceFee)))
            .Append(Row("Amount paid", Formats.Inr(m.TotalAmount), bold: true));

        var html = Layout(
            $"""
            <h1 style="margin:0 0 4px;font-size:22px;color:#222">Booking confirmed!</h1>
            <p style="margin:0 0 20px;color:#666">Hi {E(m.CustomerName)}, enjoy the show. Show this QR code at the entrance.</p>
            <h2 style="margin:0;font-size:18px;color:#222">{E(m.MovieTitle)}</h2>
            <p style="margin:2px 0 16px;color:#666">{E(m.Certificate)} · {E(m.Language)} · {E(m.TheatreAddress)}</p>
            <div style="text-align:center;margin:0 0 16px"><img src="cid:{qrContentId}" alt="Ticket QR code" width="200" height="200" style="border:1px solid #eee;border-radius:8px"></div>
            <table role="presentation" cellpadding="0" cellspacing="0" style="width:100%;border-collapse:collapse">{rows}</table>
            <p style="margin:24px 0 0;text-align:center"><a href="{E(ticketUrl)}" style="background:{Brand};color:#fff;text-decoration:none;padding:12px 24px;border-radius:6px;display:inline-block">View your e-ticket</a></p>
            """);

        var text = $"""
            Booking confirmed!

            {m.MovieTitle} ({m.Certificate}, {m.Language})
            {Formats.DateAndTime(m.StartTime)}
            {m.TheatreName}, {m.ScreenName} — {m.TheatreAddress}
            Seats: {string.Join(", ", m.Seats)}
            Booking ID: {m.Reference}
            Amount paid: {Formats.Inr(m.TotalAmount)}

            Your e-ticket: {ticketUrl}
            """;
        return (subject, html, text);
    }

    public static (string Subject, string Html, string Text) BookingCancelled(BookingEmailModel m, decimal refundAmount, string bookingsUrl)
    {
        var subject = $"Booking cancelled · {m.Reference}";
        var refundLine = refundAmount > 0
            ? $"A refund of {Formats.Inr(refundAmount)} has been initiated to your original payment method. It usually takes 5–7 working days to appear."
            : "No refund is due for this booking.";

        var html = Layout(
            $"""
            <h1 style="margin:0 0 12px;font-size:22px;color:#222">Your booking has been cancelled</h1>
            <p style="color:#444">Hi {E(m.CustomerName)}, we've cancelled booking <strong>{E(m.Reference)}</strong> for
            <strong>{E(m.MovieTitle)}</strong> on {E(Formats.DateAndTime(m.StartTime))} at {E(m.TheatreName)} (seats {E(string.Join(", ", m.Seats))}).</p>
            <p style="color:#444">{E(refundLine)}</p>
            <p style="margin:24px 0 0"><a href="{E(bookingsUrl)}" style="color:{Brand}">View my bookings</a></p>
            """);

        var text = $"""
            Your booking {m.Reference} for {m.MovieTitle} on {Formats.DateAndTime(m.StartTime)} at {m.TheatreName} has been cancelled.
            {refundLine}

            My bookings: {bookingsUrl}
            """;
        return (subject, html, text);
    }

    public static (string Subject, string Html, string Text) ShowCancelled(BookingEmailModel m, decimal refundAmount, string bookingsUrl)
    {
        var subject = $"Show cancelled: {m.MovieTitle} · {m.Reference}";
        var refundLine = $"We've initiated a full refund of {Formats.Inr(refundAmount)} to your original payment method. It usually takes 5–7 working days to appear.";

        var html = Layout(
            $"""
            <h1 style="margin:0 0 12px;font-size:22px;color:#222">We're sorry — your show was cancelled</h1>
            <p style="color:#444">Hi {E(m.CustomerName)}, the cinema has cancelled the {E(Formats.DateAndTime(m.StartTime))} show of
            <strong>{E(m.MovieTitle)}</strong> at {E(m.TheatreName)}, so booking <strong>{E(m.Reference)}</strong> has been cancelled.</p>
            <p style="color:#444">{E(refundLine)}</p>
            <p style="margin:24px 0 0"><a href="{E(bookingsUrl)}" style="color:{Brand}">Book another show</a></p>
            """);

        var text = $"""
            The {Formats.DateAndTime(m.StartTime)} show of {m.MovieTitle} at {m.TheatreName} was cancelled, so booking {m.Reference} has been cancelled.
            {refundLine}

            {bookingsUrl}
            """;
        return (subject, html, text);
    }

    private static string Layout(string content) =>
        $"""
        <!DOCTYPE html>
        <html><body style="margin:0;padding:24px;background:#f2f2f2;font-family:Segoe UI,Roboto,Helvetica,Arial,sans-serif">
        <table role="presentation" cellpadding="0" cellspacing="0" style="max-width:560px;margin:0 auto;background:#fff;border-radius:10px;overflow:hidden">
        <tr><td style="background:#333545;padding:16px 24px;color:#fff;font-size:20px;font-weight:600">book<span style="color:{Brand}">my</span>movie</td></tr>
        <tr><td style="padding:24px">{content}</td></tr>
        <tr><td style="padding:16px 24px;background:#fafafa;color:#999;font-size:12px">This is an automated message from BookMyMovie.</td></tr>
        </table></body></html>
        """;

    private static string Row(string label, string value, bool bold = false) =>
        $"""<tr><td style="padding:6px 0;color:#888;border-bottom:1px solid #f0f0f0">{E(label)}</td><td style="padding:6px 0;text-align:right;border-bottom:1px solid #f0f0f0;{(bold ? "font-weight:700;" : "")}color:#222">{E(value)}</td></tr>""";

    private static string E(string value) => HtmlEncoder.Default.Encode(value);
}
