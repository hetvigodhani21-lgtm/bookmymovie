using System.Globalization;
using System.Security.Cryptography;

namespace BookMyMovie.Web.Services;

/// <summary>Display formatting shared by views and emails (emails are rendered off the request thread).</summary>
public static class Formats
{
    public static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

    /// <summary>₹1,23,456.50 — or ₹450 for whole amounts.</summary>
    public static string Inr(decimal amount) =>
        amount == decimal.Truncate(amount) ? amount.ToString("C0", India) : amount.ToString("C2", India);

    public static string Date(DateTime value) => value.ToString("ddd, d MMM yyyy", CultureInfo.InvariantCulture);

    public static string ShortDate(DateTime value) => value.ToString("d MMM", CultureInfo.InvariantCulture);

    public static string Time(DateTime value) => value.ToString("h:mm tt", CultureInfo.InvariantCulture);

    public static string DateAndTime(DateTime value) => $"{Date(value)}, {Time(value)}";

    public static string Duration(int minutes) => $"{minutes / 60}h {minutes % 60:00}m";

    /// <summary>Indian compact notation for chart axes and labels: ₹950, ₹1.2K, ₹3.4L, ₹1.1Cr.</summary>
    public static string InrCompact(decimal amount)
    {
        static string Scaled(decimal value, string suffix) =>
            "₹" + value.ToString(value >= 100 ? "0" : "0.#", CultureInfo.InvariantCulture) + suffix;

        return Math.Abs(amount) switch
        {
            >= 1_00_00_000m => Scaled(amount / 1_00_00_000m, "Cr"),
            >= 1_00_000m => Scaled(amount / 1_00_000m, "L"),
            >= 1_000m => Scaled(amount / 1_000m, "K"),
            _ => Inr(decimal.Round(amount)),
        };
    }

    /// <summary>Stat-tile values: full figures below ₹10,000, compact above.</summary>
    public static string InrTile(decimal amount) => Math.Abs(amount) >= 10_000m ? InrCompact(amount) : Inr(amount);
}

public static class Money
{
    /// <summary>Razorpay works in the smallest currency unit (paise).</summary>
    public static long ToPaise(decimal rupees) => (long)decimal.Round(rupees * 100m, 0, MidpointRounding.AwayFromZero);

    public static decimal FromPaise(long paise) => paise / 100m;
}

public static class BookingReference
{
    // 32 characters without the easily confused I, O, 0 and 1.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string Create() => "BMM" + RandomNumberGenerator.GetString(Alphabet, 8);
}

public static class Text
{
    public static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
