using System.ComponentModel.DataAnnotations;
using BookMyMovie.Web.Models;

namespace BookMyMovie.Web.ViewModels;

public sealed record MovieCardViewModel(
    int Id,
    string Title,
    string Language,
    string Genres,
    string Certificate,
    int DurationMinutes,
    DateTime ReleaseDate,
    string? PosterPath,
    double? AverageRating,
    int ReviewCount);

/// <summary>A slide in the home page hero carousel.</summary>
public sealed record MovieHeroViewModel(
    int Id,
    string Title,
    string Description,
    string Language,
    string Genres,
    string Certificate,
    int DurationMinutes,
    DateTime ReleaseDate,
    string? PosterPath,
    string BackdropPath,
    double? AverageRating,
    int ReviewCount,
    bool IsComingSoon);

public sealed record MovieCreditViewModel(int Id, string Title, string? PosterPath, string Credit);

public sealed class HomeViewModel
{
    public City? City { get; init; }

    public IReadOnlyList<MovieHeroViewModel> Featured { get; init; } = [];

    public IReadOnlyList<MovieCardViewModel> NowShowing { get; init; } = [];

    public IReadOnlyList<MovieCardViewModel> ComingSoon { get; init; } = [];

    public IReadOnlyList<string> Languages { get; init; } = [];

    public IReadOnlyList<string> Genres { get; init; } = [];

    public string? Language { get; init; }

    public string? Genre { get; init; }

    public string? Search { get; init; }

    public bool HasFilters => !string.IsNullOrEmpty(Language) || !string.IsNullOrEmpty(Genre) || !string.IsNullOrEmpty(Search);
}

public sealed record ReviewItemViewModel(int Id, string UserName, int Rating, string? Comment, DateTime UpdatedAt, bool IsMine);

public sealed class ReviewFormViewModel
{
    public int MovieId { get; set; }

    [Range(1, 5, ErrorMessage = "Please pick a rating between 1 and 5 stars.")]
    public int Rating { get; set; }

    [StringLength(1000)]
    public string? Comment { get; set; }

    public bool IsExisting { get; set; }

    public int? ReviewId { get; set; }
}

public sealed class MovieDetailsViewModel
{
    public required Movie Movie { get; init; }

    public City? City { get; init; }

    public double? AverageRating { get; init; }

    public int ReviewCount { get; init; }

    public IReadOnlyList<ReviewItemViewModel> Reviews { get; init; } = [];

    /// <summary>Null for anonymous visitors.</summary>
    public ReviewFormViewModel? ReviewForm { get; init; }

    public bool HasShowsInCity { get; init; }

    public bool IsComingSoon { get; init; }
}

public sealed record ShowtimeViewModel(
    int ShowId,
    DateTime StartTime,
    string ScreenName,
    int TotalSeats,
    int AvailableSeats,
    decimal MinPrice,
    decimal MaxPrice)
{
    /// <summary>CSS hint: available, filling (30% or less left) or sold-out.</summary>
    public string Availability =>
        AvailableSeats <= 0 ? "sold-out" : AvailableSeats * 100 <= TotalSeats * 30 ? "filling" : "available";
}

public sealed record TheatreShowtimesViewModel(int TheatreId, string Name, string Address, IReadOnlyList<ShowtimeViewModel> Shows);

public sealed class ShowtimesViewModel
{
    public required Movie Movie { get; init; }

    public City? City { get; init; }

    public DateTime SelectedDate { get; init; }

    public IReadOnlyList<DateTime> Dates { get; init; } = [];

    public IReadOnlySet<DateTime> DatesWithShows { get; init; } = new HashSet<DateTime>();

    public IReadOnlyList<TheatreShowtimesViewModel> Theatres { get; init; } = [];
}
