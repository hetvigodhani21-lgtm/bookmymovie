using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class ShowsController(AppDbContext db, IAppClock clock, BookingService bookings) : AdminControllerBase
{
    public async Task<IActionResult> Index(
        DateTime? date, int? cityId, int? movieId, bool includeCancelled = false, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = db.Shows.AsNoTracking();
        if (date is not null)
        {
            var day = date.Value.Date;
            query = query.Where(s => s.StartTime >= day && s.StartTime < day.AddDays(1));
        }
        else
        {
            var today = clock.Today;
            query = query.Where(s => s.StartTime >= today);
        }

        if (cityId is not null) query = query.Where(s => s.Screen.Theatre.CityId == cityId);
        if (movieId is not null) query = query.Where(s => s.MovieId == movieId);
        if (!includeCancelled) query = query.Where(s => !s.IsCancelled);

        var shows = await query
            .OrderBy(s => s.StartTime).ThenBy(s => s.Screen.Theatre.Name)
            .Select(s => new ShowRow(
                s.Id,
                s.Movie.Title,
                s.Screen.Theatre.Name,
                s.Screen.Theatre.City.Name,
                s.Screen.Name,
                s.StartTime,
                s.EndTime,
                s.IsCancelled,
                s.Reservations.Count(r => r.Status == ReservationStatus.Booked),
                s.Screen.Seats.Count(),
                s.Bookings.Count(b => b.Status == BookingStatus.Confirmed)))
            .ToPagedResultAsync(page, PageSize, cancellationToken);

        return View(new ShowListViewModel
        {
            Shows = shows,
            Date = date,
            CityId = cityId,
            MovieId = movieId,
            IncludeCancelled = includeCancelled,
            Cities = await db.Cities.AsNoTracking().OrderBy(c => c.Name)
                .Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == cityId)).ToListAsync(cancellationToken),
            Movies = await db.Movies.AsNoTracking().OrderBy(m => m.Title)
                .Select(m => new SelectListItem(m.Title, m.Id.ToString(), m.Id == movieId)).ToListAsync(cancellationToken),
        });
    }

    public async Task<IActionResult> Create(int? movieId, int? screenId, CancellationToken cancellationToken)
    {
        var form = new ShowFormModel { MovieId = movieId, ScreenId = screenId, Date = clock.Today.AddDays(1) };
        await FillOptionsAsync(form, cancellationToken);
        return View("Form", form);
    }

    [HttpPost]
    public async Task<IActionResult> Create(ShowFormModel form, CancellationToken cancellationToken)
    {
        var (movie, screen) = await LoadSelectionAsync(form, cancellationToken);
        if (!ModelState.IsValid)
        {
            await FillOptionsAsync(form, cancellationToken);
            return View("Form", form);
        }

        var now = clock.Now;
        var created = new List<DateTime>();
        var skipped = new List<string>();
        for (var day = 0; day < form.RepeatDays; day++)
        {
            var start = form.Date.Date.AddDays(day) + form.StartTime;
            var end = ShowScheduling.CalculateEndTime(start, movie!.DurationMinutes);
            if (start <= now)
            {
                skipped.Add($"{Formats.DateAndTime(start)} (in the past)");
                continue;
            }

            if (start.Date < movie.ReleaseDate)
            {
                skipped.Add($"{Formats.DateAndTime(start)} (before the release date)");
                continue;
            }

            var clash = await ShowScheduling.FindOverlapAsync(db, screen!.Id, start, end, null, cancellationToken);
            if (clash is not null)
            {
                skipped.Add($"{Formats.DateAndTime(start)} (overlaps {clash.Movie.Title} at {Formats.Time(clash.StartTime)})");
                continue;
            }

            db.Shows.Add(new Show
            {
                MovieId = movie.Id,
                ScreenId = screen.Id,
                StartTime = start,
                EndTime = end,
                RegularPrice = form.RegularPrice,
                PremiumPrice = form.PremiumPrice,
                ReclinerPrice = form.ReclinerPrice,
            });
            created.Add(start);
        }

        if (created.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "No shows were created: " + string.Join("; ", skipped));
            await FillOptionsAsync(form, cancellationToken);
            return View("Form", form);
        }

        await db.SaveChangesAsync(cancellationToken);
        var message = $"Scheduled {created.Count} show(s) of {movie!.Title}.";
        if (skipped.Count > 0)
        {
            message += " Skipped: " + string.Join("; ", skipped);
        }

        Success(message);
        return RedirectToAction(nameof(Index), new { date = created[0].ToString("yyyy-MM-dd") });
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var show = await db.Shows.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (show is null)
        {
            return NotFound();
        }

        if (await HasBookingsAsync(id, cancellationToken))
        {
            Error("This show already has bookings, so its time, screen and prices can't change. Cancel it instead if needed.");
            return RedirectToAction(nameof(Index), new { date = show.StartTime.ToString("yyyy-MM-dd") });
        }

        var form = new ShowFormModel
        {
            Id = show.Id,
            MovieId = show.MovieId,
            ScreenId = show.ScreenId,
            Date = show.StartTime.Date,
            StartTime = show.StartTime.TimeOfDay,
            RegularPrice = show.RegularPrice,
            PremiumPrice = show.PremiumPrice,
            ReclinerPrice = show.ReclinerPrice,
        };
        await FillOptionsAsync(form, cancellationToken);
        return View("Form", form);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, ShowFormModel form, CancellationToken cancellationToken)
    {
        var show = await db.Shows.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (show is null)
        {
            return NotFound();
        }

        form.Id = id;
        form.RepeatDays = 1;
        if (show.IsCancelled || await HasBookingsAsync(id, cancellationToken))
        {
            Error("Cancelled shows and shows with bookings can't be edited.");
            return RedirectToAction(nameof(Index));
        }

        var (movie, screen) = await LoadSelectionAsync(form, cancellationToken);
        if (ModelState.IsValid)
        {
            var start = form.Date.Date + form.StartTime;
            var end = ShowScheduling.CalculateEndTime(start, movie!.DurationMinutes);
            if (start <= clock.Now)
            {
                ModelState.AddModelError(nameof(form.Date), "The show must start in the future.");
            }
            else if (start.Date < movie.ReleaseDate)
            {
                ModelState.AddModelError(nameof(form.Date), $"{movie.Title} releases on {Formats.Date(movie.ReleaseDate)}.");
            }
            else if (await ShowScheduling.FindOverlapAsync(db, screen!.Id, start, end, id, cancellationToken) is { } clash)
            {
                ModelState.AddModelError(nameof(form.StartTime), $"Overlaps {clash.Movie.Title} at {Formats.DateAndTime(clash.StartTime)} on this screen.");
            }
            else
            {
                show.MovieId = movie.Id;
                show.ScreenId = screen.Id;
                show.StartTime = start;
                show.EndTime = end;
                show.RegularPrice = form.RegularPrice;
                show.PremiumPrice = form.PremiumPrice;
                show.ReclinerPrice = form.ReclinerPrice;
                await db.SaveChangesAsync(cancellationToken);
                Success("Show updated.");
                return RedirectToAction(nameof(Index), new { date = start.ToString("yyyy-MM-dd") });
            }
        }

        await FillOptionsAsync(form, cancellationToken);
        return View("Form", form);
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id, CancelShowModel form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            Error("Please give a reason for cancelling the show (it is included in the customer email).");
            return RedirectToAction(nameof(Index));
        }

        var (succeeded, message) = await bookings.CancelShowAsync(id, form.Reason.Trim(), cancellationToken);
        if (succeeded) Success(message); else Error(message);
        return RedirectToAction(nameof(Index), new { includeCancelled = true });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var show = await db.Shows.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (show is null)
        {
            return NotFound();
        }

        if (await db.Bookings.AnyAsync(b => b.ShowId == id, cancellationToken))
        {
            Error("This show has bookings (including unpaid or cancelled ones) and can't be deleted. Cancel it instead.");
            return RedirectToAction(nameof(Index));
        }

        db.Shows.Remove(show);
        await db.SaveChangesAsync(cancellationToken);
        Success("Show deleted.");
        return RedirectToAction(nameof(Index), new { date = show.StartTime.ToString("yyyy-MM-dd") });
    }

    private Task<bool> HasBookingsAsync(int showId, CancellationToken cancellationToken) =>
        db.Bookings.AnyAsync(b => b.ShowId == showId && b.Status != BookingStatus.Expired, cancellationToken);

    private async Task<(Movie? Movie, Screen? Screen)> LoadSelectionAsync(ShowFormModel form, CancellationToken cancellationToken)
    {
        var movie = form.MovieId is null ? null : await db.Movies.AsNoTracking().FirstOrDefaultAsync(m => m.Id == form.MovieId && m.IsActive, cancellationToken);
        var screen = form.ScreenId is null ? null : await db.Screens.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == form.ScreenId && s.Theatre.IsActive && s.Seats.Any(), cancellationToken);
        if (movie is null) ModelState.AddModelError(nameof(form.MovieId), "Choose an active movie.");
        if (screen is null) ModelState.AddModelError(nameof(form.ScreenId), "Choose a screen in an active theatre.");
        return (movie, screen);
    }

    private async Task FillOptionsAsync(ShowFormModel form, CancellationToken cancellationToken)
    {
        form.Movies = await db.Movies.AsNoTracking()
            .Where(m => m.IsActive)
            .OrderBy(m => m.Title)
            .Select(m => new SelectListItem($"{m.Title} ({m.Language}, {m.DurationMinutes} min)", m.Id.ToString(), m.Id == form.MovieId))
            .ToListAsync(cancellationToken);

        var screens = await db.Screens.AsNoTracking()
            .Where(s => s.Theatre.IsActive)
            .OrderBy(s => s.Theatre.City.Name).ThenBy(s => s.Theatre.Name).ThenBy(s => s.Name)
            .Select(s => new { s.Id, City = s.Theatre.City.Name, Theatre = s.Theatre.Name, s.Name })
            .ToListAsync(cancellationToken);
        var groups = screens.Select(s => s.City).Distinct().ToDictionary(city => city, city => new SelectListGroup { Name = city });
        form.Screens = screens
            .Select(s => new SelectListItem($"{s.Theatre} · {s.Name}", s.Id.ToString(), s.Id == form.ScreenId) { Group = groups[s.City] })
            .ToList();
    }
}
