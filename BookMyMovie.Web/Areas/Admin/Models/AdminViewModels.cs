using System.ComponentModel.DataAnnotations;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;

namespace BookMyMovie.Web.Areas.Admin.Models;

public sealed record PagerViewModel(int Page, int TotalPages, int TotalCount, string Action, IReadOnlyDictionary<string, object?> RouteValues)
{
    public RouteValueDictionary RouteFor(int page)
    {
        var values = new RouteValueDictionary(RouteValues.Where(kv => kv.Value is not null and not ""));
        values["page"] = page;
        return values;
    }

    public static PagerViewModel For<T>(PagedResult<T> result, string action, object? routeValues = null) =>
        new(result.Page, result.TotalPages, result.TotalCount, action, new RouteValueDictionary(routeValues));
}

// Dashboard -------------------------------------------------------------------

public static class ChartScale
{
    /// <summary>A clean axis maximum and tick step (1, 2, 2.5 or 5 × 10ⁿ) covering <paramref name="max"/>.</summary>
    public static (decimal Max, decimal Step) Nice(decimal max, int ticks = 4)
    {
        if (max <= 0)
        {
            return (ticks * 250m, 250m);
        }

        var raw = (double)max / ticks;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var residual = raw / magnitude;
        var nice = residual <= 1 ? 1 : residual <= 2 ? 2 : residual <= 2.5 ? 2.5 : residual <= 5 ? 5 : 10;
        var step = (decimal)(nice * magnitude);
        return (step * ticks, step);
    }
}

public sealed record DailyRevenue(DateTime Day, decimal Revenue, int Bookings);

public sealed record TopMovie(string Title, int Tickets, decimal Revenue);

public sealed class DashboardViewModel
{
    public int BookingsToday { get; init; }
    public int TicketsToday { get; init; }
    public decimal RevenueToday { get; init; }
    public decimal RevenueLast7Days { get; init; }
    public int ShowsNext24Hours { get; init; }
    public int SeatsBookedNext24Hours { get; init; }
    public int SeatCapacityNext24Hours { get; init; }
    public int PendingRefunds { get; init; }
    public int FailedRefunds { get; init; }
    public IReadOnlyList<DailyRevenue> Daily { get; init; } = [];
    public IReadOnlyList<TopMovie> TopMovies { get; init; } = [];
    public IReadOnlyList<BookingRow> RecentBookings { get; init; } = [];

    public int OccupancyPercent => SeatCapacityNext24Hours == 0 ? 0 : (int)Math.Round(SeatsBookedNext24Hours * 100.0 / SeatCapacityNext24Hours);
}

// Cities ----------------------------------------------------------------------

public sealed record CityRow(int Id, string Name, string State, bool IsActive, int TheatreCount);

public sealed class CityFormModel
{
    public int? Id { get; set; }

    [Required, StringLength(60)]
    public string Name { get; set; } = string.Empty;

    [Required, StringLength(60)]
    public string State { get; set; } = string.Empty;

    [Display(Name = "Active (visible to customers)")]
    public bool IsActive { get; set; } = true;
}

// Theatres and screens -------------------------------------------------------------

public sealed record TheatreRow(int Id, string Name, string City, string Address, bool IsActive, int ScreenCount);

public sealed class TheatreFormModel
{
    public int? Id { get; set; }

    [Required, Display(Name = "City")]
    public int? CityId { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required, StringLength(250)]
    public string Address { get; set; } = string.Empty;

    [Display(Name = "Active (taking bookings)")]
    public bool IsActive { get; set; } = true;

    public IEnumerable<SelectListItem> Cities { get; set; } = [];
}

public sealed record ScreenRow(int Id, string Name, int Rows, int SeatsPerRow, int SeatCount, int ShowCount, int UpcomingShows);

public sealed class TheatreDetailsViewModel
{
    public required Theatre Theatre { get; init; }
    public IReadOnlyList<ScreenRow> Screens { get; init; } = [];
}

public sealed class ScreenFormModel : IValidatableObject
{
    public int? Id { get; set; }

    public int TheatreId { get; set; }

    public string TheatreName { get; set; } = string.Empty;

    [Required, StringLength(50)]
    public string Name { get; set; } = string.Empty;

    [Range(1, SeatLayout.MaxRows)]
    public int Rows { get; set; } = 10;

    [Range(1, SeatLayout.MaxSeatsPerRow), Display(Name = "Seats per row")]
    public int SeatsPerRow { get; set; } = 14;

    [Range(0, SeatLayout.MaxRows), Display(Name = "Recliner rows (at the back)")]
    public int ReclinerRows { get; set; } = 2;

    [Range(0, SeatLayout.MaxRows), Display(Name = "Premium rows (in front of the recliners)")]
    public int PremiumRows { get; set; } = 4;

    [Range(0, SeatLayout.MaxSeatsPerRow), Display(Name = "Aisle after seat number (0 = none)")]
    public int AisleAfter { get; set; } = 7;

    /// <summary>Once a screen has shows, its seats are referenced by bookings and the layout can't change.</summary>
    public bool LayoutLocked { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (ReclinerRows + PremiumRows > Rows)
        {
            yield return new ValidationResult("Recliner and premium rows can't add up to more than the number of rows.", [nameof(PremiumRows)]);
        }

        if (AisleAfter >= SeatsPerRow)
        {
            yield return new ValidationResult("The aisle must come before the last seat in the row.", [nameof(AisleAfter)]);
        }
    }
}

public sealed class ScreenDetailsViewModel
{
    public required Screen Screen { get; init; }
    public IReadOnlyList<SeatSectionViewModel> Sections { get; init; } = [];
    public int ShowCount { get; init; }
}

// Movies ----------------------------------------------------------------------

public sealed record MovieRow(int Id, string Title, string Language, string Certificate, DateTime ReleaseDate, bool IsActive, string? PosterPath, int UpcomingShows, double? Rating);

public sealed class MovieFormModel
{
    public int? Id { get; set; }

    [Required, StringLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required, StringLength(2000)]
    public string Description { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string Language { get; set; } = string.Empty;

    [Required, StringLength(100), Display(Name = "Genres (comma-separated)")]
    public string Genres { get; set; } = string.Empty;

    [Range(30, 300), Display(Name = "Duration (minutes)")]
    public int DurationMinutes { get; set; } = 120;

    [Required, RegularExpression(@"^(U|UA7\+|UA13\+|UA16\+|A|UA)$", ErrorMessage = "Choose a CBFC certificate.")]
    public string Certificate { get; set; } = "UA13+";

    [DataType(DataType.Date), Display(Name = "Release date")]
    public DateTime ReleaseDate { get; set; } = DateTime.Today;

    [StringLength(200), Display(Name = "YouTube trailer link (optional)")]
    public string? TrailerUrl { get; set; }

    [Display(Name = "Poster, 2:3 (JPG, PNG or WebP, up to 2 MB)")]
    public IFormFile? Poster { get; set; }

    [Display(Name = "Remove the current poster")]
    public bool RemovePoster { get; set; }

    public string? CurrentPosterPath { get; set; }

    [Display(Name = "Backdrop, 16:9 (JPG, PNG or WebP, up to 4 MB)")]
    public IFormFile? Backdrop { get; set; }

    [Display(Name = "Remove the current backdrop")]
    public bool RemoveBackdrop { get; set; }

    public string? CurrentBackdropPath { get; set; }

    [StringLength(300), Display(Name = "Photo credit (optional)")]
    public string? ImageCredit { get; set; }

    [Display(Name = "Active (listed on the site)")]
    public bool IsActive { get; set; } = true;
}

// Shows -----------------------------------------------------------------------

public sealed record ShowRow(
    int Id,
    string Movie,
    string Theatre,
    string City,
    string Screen,
    DateTime StartTime,
    DateTime EndTime,
    bool IsCancelled,
    int SeatsBooked,
    int Capacity,
    int Bookings);

public sealed class ShowListViewModel
{
    public required PagedResult<ShowRow> Shows { get; init; }
    public DateTime? Date { get; init; }
    public int? CityId { get; init; }
    public int? MovieId { get; init; }
    public bool IncludeCancelled { get; init; }
    public IEnumerable<SelectListItem> Cities { get; init; } = [];
    public IEnumerable<SelectListItem> Movies { get; init; } = [];
}

public sealed class ShowFormModel : IValidatableObject
{
    public int? Id { get; set; }

    [Required, Display(Name = "Movie")]
    public int? MovieId { get; set; }

    [Required, Display(Name = "Screen")]
    public int? ScreenId { get; set; }

    [DataType(DataType.Date)]
    public DateTime Date { get; set; } = DateTime.Today.AddDays(1);

    [DataType(DataType.Time), Display(Name = "Start time")]
    public TimeSpan StartTime { get; set; } = new(18, 0, 0);

    [Range(1, 10000), Display(Name = "Regular price (₹)")]
    public decimal RegularPrice { get; set; } = 180;

    [Range(1, 10000), Display(Name = "Premium price (₹)")]
    public decimal PremiumPrice { get; set; } = 260;

    [Range(1, 10000), Display(Name = "Recliner price (₹)")]
    public decimal ReclinerPrice { get; set; } = 450;

    [Range(1, 14), Display(Name = "Repeat on the following days")]
    public int RepeatDays { get; set; } = 1;

    public IEnumerable<SelectListItem> Movies { get; set; } = [];

    public IEnumerable<SelectListItem> Screens { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartTime < TimeSpan.Zero || StartTime >= TimeSpan.FromDays(1))
        {
            yield return new ValidationResult("Enter a valid start time.", [nameof(StartTime)]);
        }
    }
}

public sealed class CancelShowModel
{
    [Required, StringLength(200)]
    public string Reason { get; set; } = string.Empty;
}

// Coupons ---------------------------------------------------------------------

public sealed record CouponRow(int Id, string Code, string Description, DiscountType Type, decimal Value, decimal? MaxDiscount, decimal MinOrder, DateTime ValidFrom, DateTime ValidTo, int? UsageLimit, int PerUserLimit, int TimesUsed, bool IsActive);

public sealed class CouponFormModel : IValidatableObject
{
    public int? Id { get; set; }

    [Required, StringLength(20), RegularExpression("^[A-Za-z0-9]+$", ErrorMessage = "Use letters and numbers only.")]
    public string Code { get; set; } = string.Empty;

    [Required, StringLength(200)]
    public string Description { get; set; } = string.Empty;

    [Display(Name = "Discount type")]
    public DiscountType DiscountType { get; set; } = DiscountType.Percentage;

    [Range(0.01, 100000), Display(Name = "Discount value (% or ₹)")]
    public decimal DiscountValue { get; set; } = 10;

    [Range(0.01, 100000), Display(Name = "Maximum discount (₹, optional)")]
    public decimal? MaxDiscountAmount { get; set; }

    [Range(0, 100000), Display(Name = "Minimum ticket total (₹)")]
    public decimal MinOrderAmount { get; set; }

    [DataType(DataType.Date), Display(Name = "Valid from")]
    public DateTime ValidFrom { get; set; } = DateTime.Today;

    [DataType(DataType.Date), Display(Name = "Valid until (inclusive)")]
    public DateTime ValidTo { get; set; } = DateTime.Today.AddMonths(1);

    [Range(1, 1000000), Display(Name = "Total uses allowed (optional)")]
    public int? UsageLimit { get; set; }

    [Range(1, 100), Display(Name = "Uses per customer")]
    public int PerUserLimit { get; set; } = 1;

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DiscountType == DiscountType.Percentage && DiscountValue > 100)
        {
            yield return new ValidationResult("A percentage discount can't exceed 100%.", [nameof(DiscountValue)]);
        }

        if (ValidTo.Date < ValidFrom.Date)
        {
            yield return new ValidationResult("The end date must be on or after the start date.", [nameof(ValidTo)]);
        }
    }
}

// Reviews, bookings and tickets ------------------------------------------------------

public sealed record ReviewRow(int Id, int MovieId, string Movie, string Customer, string Email, int Rating, string? Comment, DateTime UpdatedAt);

public sealed class ReviewListViewModel
{
    public required PagedResult<ReviewRow> Reviews { get; init; }
    public int? MovieId { get; init; }
    public IEnumerable<SelectListItem> Movies { get; init; } = [];
}

public sealed record BookingRow(
    string Reference,
    string Customer,
    string Email,
    string Movie,
    string Theatre,
    DateTime ShowTime,
    int Seats,
    decimal Total,
    BookingStatus Status,
    DateTime CreatedAt,
    bool HasRefundIssue);

public sealed class BookingListViewModel
{
    public required PagedResult<BookingRow> Bookings { get; init; }
    public string? Query { get; init; }
    public BookingStatus? Status { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}

public sealed class TicketVerifyViewModel
{
    public string? Code { get; init; }
    public bool? SignatureValid { get; init; }
    public TicketViewModel? Ticket { get; init; }
    public string? Error { get; init; }
}
