using System.Diagnostics.CodeAnalysis;

namespace BookMyMovie.Web.Options;

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>Base URL used for links in emails (which are sent outside of any HTTP request).</summary>
    public string PublicBaseUrl { get; set; } = "https://localhost:7193";
}

public sealed class BookingOptions
{
    public const string Section = "Booking";

    /// <summary>How long the customer has to pay after selecting seats.</summary>
    public int HoldMinutes { get; set; } = 10;

    /// <summary>Extra time seats stay reserved after the hold ends, so a payment finishing at the deadline still lands.</summary>
    public int GraceMinutes { get; set; } = 2;

    public int MaxSeats { get; set; } = 10;

    public int MaxPendingPerUser { get; set; } = 3;

    public decimal ConvenienceFeePerTicket { get; set; } = 30m;

    public int CancellationCutoffHours { get; set; } = 2;
}

public sealed class JobOptions
{
    public const string Section = "Jobs";

    public int SweepSeconds { get; set; } = 60;
}

public sealed class PaymentOptions
{
    public const string Section = "Payments";

    public const string Razorpay = "Razorpay";
    public const string Fake = "Fake";

    /// <summary>"Razorpay" (default) or "Fake" (development only).</summary>
    public string Provider { get; set; } = Razorpay;
}

public sealed class RazorpayOptions
{
    public const string Section = "Razorpay";

    public string KeyId { get; set; } = string.Empty;

    public string KeySecret { get; set; } = string.Empty;

    public string MerchantName { get; set; } = "BookMyMovie";

    public string ThemeColor { get; set; } = "#f84464";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(KeyId) && !string.IsNullOrWhiteSpace(KeySecret);
}

public sealed class EmailOptions
{
    public const string Section = "Email";

    public string FromAddress { get; set; } = "tickets@bookmymovie.local";

    public string FromName { get; set; } = "BookMyMovie";

    /// <summary>Where emails are written as .eml files when no SMTP host is configured (relative to the content root).</summary>
    public string PickupDirectory { get; set; } = "App_Data/mail";

    public SmtpOptions Smtp { get; set; } = new();
}

public sealed class SmtpOptions
{
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    [MemberNotNullWhen(true, nameof(Host))]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}

public sealed class TicketOptions
{
    public const string Section = "Tickets";

    /// <summary>Secret used to sign QR codes so tickets can't be forged.</summary>
    public string SigningKey { get; set; } = string.Empty;
}

public sealed class SeedOptions
{
    public const string Section = "Seed";

    public bool Enabled { get; set; } = true;

    /// <summary>Schedule demo shows for any screen/day in the next week that has none.</summary>
    public bool TopUpShows { get; set; } = true;

    public string AdminEmail { get; set; } = "admin@bookmymovie.local";

    public string AdminPassword { get; set; } = "Admin@123";

    public string DemoPassword { get; set; } = "User@123";
}
