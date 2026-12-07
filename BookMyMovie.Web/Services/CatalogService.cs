using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Services;

/// <summary>Read-only queries behind the customer browsing pages.</summary>
public sealed class CatalogService(AppDbContext db, IAppClock clock)
{
    public const int ShowtimeDays = 7;

    public async Task<HomeViewModel> GetHomeAsync(
        City? city, string? language, string? genre, string? search, CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var today = clock.Today;
        language = string.IsNullOrWhiteSpace(language) ? null : language.Trim();
        genre = string.IsNullOrWhiteSpace(genre) ? null : genre.Trim();
        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();

        var movies = db.Movies.AsNoTracking().Where(m => m.IsActive);
        if (language is not null) movies = movies.Where(m => m.Language == language);
        if (genre is not null) movies = movies.Where(m => m.Genres.Contains(genre));
        if (search is not null) movies = movies.Where(m => m.Title.Contains(search));

        IReadOnlyList<MovieCardViewModel> nowShowing = [];
        if (city is not null)
        {
            var cityId = city.Id;
            nowShowing = await ProjectCards(movies
                    .Where(m => m.Shows.Any(s => !s.IsCancelled && s.StartTime > now
                                                 && s.Screen.Theatre.CityId == cityId && s.Screen.Theatre.IsActive))
                    .OrderByDescending(m => m.ReleaseDate))
                .ToListAsync(cancellationToken);
        }

        var nowShowingIds = nowShowing.Select(m => m.Id).ToHashSet();
        var comingSoon = (await ProjectCards(movies.Where(m => m.ReleaseDate > today).OrderBy(m => m.ReleaseDate))
                .ToListAsync(cancellationToken))
            .Where(m => !nowShowingIds.Contains(m.Id))
            .ToList();

        var facets = await db.Movies.AsNoTracking()
            .Where(m => m.IsActive)
            .Select(m => new { m.Language, m.Genres })
            .ToListAsync(cancellationToken);

        return new HomeViewModel
        {
            City = city,
            Featured = search is null && language is null && genre is null
                ? await GetFeaturedAsync(nowShowing.Select(m => m.Id).ToList(), cancellationToken)
                : [],
            NowShowing = nowShowing,
            ComingSoon = comingSoon,
            Languages = facets.Select(f => f.Language).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList(),
            Genres = facets
                .SelectMany(f => f.Genres.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order()
                .ToList(),
            Language = language,
            Genre = genre,
            Search = search,
        };
    }

    public async Task<MovieDetailsViewModel?> GetMovieDetailsAsync(
        int movieId, City? city, string? userId, CancellationToken cancellationToken)
    {
        var movie = await db.Movies.AsNoTracking().FirstOrDefaultAsync(m => m.Id == movieId && m.IsActive, cancellationToken);
        if (movie is null)
        {
            return null;
        }

        var now = clock.Now;
        var reviews = db.Reviews.AsNoTracking().Where(r => r.MovieId == movieId);
        var average = await reviews.AverageAsync(r => (double?)r.Rating, cancellationToken);
        var count = await reviews.CountAsync(cancellationToken);
        var latest = await reviews
            .OrderByDescending(r => r.UpdatedAt)
            .Take(20)
            .Select(r => new ReviewItemViewModel(r.Id, r.User.FullName, r.Rating, r.Comment, r.UpdatedAt, r.UserId == userId))
            .ToListAsync(cancellationToken);

        ReviewFormViewModel? form = null;
        if (userId is not null)
        {
            var mine = await reviews.FirstOrDefaultAsync(r => r.UserId == userId, cancellationToken);
            form = new ReviewFormViewModel
            {
                MovieId = movieId,
                Rating = mine?.Rating ?? 0,
                Comment = mine?.Comment,
                IsExisting = mine is not null,
                ReviewId = mine?.Id,
            };
        }

        var hasShows = city is not null && await db.Shows.AnyAsync(
            s => s.MovieId == movieId && !s.IsCancelled && s.StartTime > now
                 && s.Screen.Theatre.CityId == city.Id && s.Screen.Theatre.IsActive,
            cancellationToken);

        return new MovieDetailsViewModel
        {
            Movie = movie,
            City = city,
            AverageRating = average,
            ReviewCount = count,
            Reviews = latest,
            ReviewForm = form,
            HasShowsInCity = hasShows,
            IsComingSoon = movie.ReleaseDate > clock.Today,
        };
    }

    public async Task<ShowtimesViewModel?> GetShowtimesAsync(
        int movieId, City? city, DateTime? date, CancellationToken cancellationToken)
    {
        var movie = await db.Movies.AsNoTracking().FirstOrDefaultAsync(m => m.Id == movieId && m.IsActive, cancellationToken);
        if (movie is null)
        {
            return null;
        }

        var now = clock.Now;
        var today = clock.Today;
        var dates = Enumerable.Range(0, ShowtimeDays).Select(offset => today.AddDays(offset)).ToList();
        var windowEnd = today.AddDays(ShowtimeDays);

        var datesWithShows = new HashSet<DateTime>();
        var theatres = new List<TheatreShowtimesViewModel>();
        var selected = date?.Date is { } requested && requested >= today && requested < windowEnd ? requested : today;

        if (city is not null)
        {
            var cityId = city.Id;
            var upcoming = db.Shows.AsNoTracking()
                .Where(s => s.MovieId == movieId && !s.IsCancelled && s.StartTime > now
                            && s.Screen.Theatre.CityId == cityId && s.Screen.Theatre.IsActive);

            var showDays = await upcoming
                .Where(s => s.StartTime < windowEnd)
                .Select(s => s.StartTime)
                .ToListAsync(cancellationToken);
            datesWithShows = showDays.Select(d => d.Date).ToHashSet();

            // Without an explicit date, jump to the first day that actually has shows.
            if (date is null && !datesWithShows.Contains(selected) && datesWithShows.Count > 0)
            {
                selected = datesWithShows.Min();
            }

            var dayEnd = selected.AddDays(1);
            var rows = await upcoming
                .Where(s => s.StartTime >= selected && s.StartTime < dayEnd)
                .OrderBy(s => s.Screen.Theatre.Name)
                .ThenBy(s => s.StartTime)
                .Select(s => new
                {
                    s.Id,
                    s.StartTime,
                    ScreenName = s.Screen.Name,
                    s.Screen.TheatreId,
                    TheatreName = s.Screen.Theatre.Name,
                    TheatreAddress = s.Screen.Theatre.Address,
                    TotalSeats = s.Screen.Seats.Count(),
                    TakenSeats = s.Reservations.Count(r => r.Status == ReservationStatus.Booked || r.HeldUntil > now),
                    s.RegularPrice,
                    s.PremiumPrice,
                    s.ReclinerPrice,
                })
                .ToListAsync(cancellationToken);

            theatres = rows
                .GroupBy(r => (r.TheatreId, r.TheatreName, r.TheatreAddress))
                .Select(g => new TheatreShowtimesViewModel(
                    g.Key.TheatreId,
                    g.Key.TheatreName,
                    g.Key.TheatreAddress,
                    g.Select(r => new ShowtimeViewModel(
                            r.Id,
                            r.StartTime,
                            r.ScreenName,
                            r.TotalSeats,
                            Math.Max(0, r.TotalSeats - r.TakenSeats),
                            Math.Min(r.RegularPrice, Math.Min(r.PremiumPrice, r.ReclinerPrice)),
                            Math.Max(r.RegularPrice, Math.Max(r.PremiumPrice, r.ReclinerPrice))))
                        .ToList()))
                .ToList();
        }

        return new ShowtimesViewModel
        {
            Movie = movie,
            City = city,
            SelectedDate = selected,
            Dates = dates,
            DatesWithShows = datesWithShows,
            Theatres = theatres,
        };
    }

    /// <summary>Hero slides: the best-rated movies playing in the city (with artwork), then upcoming releases.</summary>
    private async Task<IReadOnlyList<MovieHeroViewModel>> GetFeaturedAsync(IReadOnlyList<int> nowShowingIds, CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var candidates = await db.Movies.AsNoTracking()
            .Where(m => m.IsActive && m.BackdropPath != null && (nowShowingIds.Contains(m.Id) || m.ReleaseDate > today))
            .Select(m => new MovieHeroViewModel(
                m.Id,
                m.Title,
                m.Description,
                m.Language,
                m.Genres,
                m.Certificate,
                m.DurationMinutes,
                m.ReleaseDate,
                m.PosterPath,
                m.BackdropPath!,
                m.Reviews.Average(r => (double?)r.Rating),
                m.Reviews.Count(),
                m.ReleaseDate > today))
            .ToListAsync(cancellationToken);

        return candidates
            .OrderBy(m => m.IsComingSoon)
            .ThenByDescending(m => m.AverageRating ?? 0)
            .ThenByDescending(m => m.ReleaseDate)
            .Take(5)
            .ToList();
    }

    public async Task<IReadOnlyList<MovieCreditViewModel>> GetImageCreditsAsync(CancellationToken cancellationToken) =>
        await db.Movies.AsNoTracking()
            .Where(m => m.IsActive && m.ImageCredit != null)
            .OrderBy(m => m.Title)
            .Select(m => new MovieCreditViewModel(m.Id, m.Title, m.PosterPath, m.ImageCredit!))
            .ToListAsync(cancellationToken);

    private static IQueryable<MovieCardViewModel> ProjectCards(IQueryable<Movie> movies) =>
        movies.Select(m => new MovieCardViewModel(
            m.Id,
            m.Title,
            m.Language,
            m.Genres,
            m.Certificate,
            m.DurationMinutes,
            m.ReleaseDate,
            m.PosterPath,
            m.Reviews.Average(r => (double?)r.Rating),
            m.Reviews.Count()));
}
