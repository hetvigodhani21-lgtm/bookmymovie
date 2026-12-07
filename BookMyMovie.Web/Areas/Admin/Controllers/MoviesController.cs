using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class MoviesController(AppDbContext db, IAppClock clock, MovieImageStorage images) : AdminControllerBase
{
    private const long MaxRequestBytes = 8 * 1024 * 1024;

    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken cancellationToken = default)
    {
        var now = clock.Now;
        var query = db.Movies.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(m => m.Title.Contains(term));
        }

        var movies = await query
            .OrderByDescending(m => m.ReleaseDate)
            .Select(m => new MovieRow(
                m.Id, m.Title, m.Language, m.Certificate, m.ReleaseDate, m.IsActive, m.PosterPath,
                m.Shows.Count(s => !s.IsCancelled && s.StartTime > now),
                m.Reviews.Average(r => (double?)r.Rating)))
            .ToPagedResultAsync(page, PageSize, cancellationToken);

        ViewBag.Query = q;
        return View(movies);
    }

    public IActionResult Create() => View("Form", new MovieFormModel { ReleaseDate = clock.Today });

    [HttpPost]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> Create(MovieFormModel form, CancellationToken cancellationToken)
    {
        var trailerId = ValidateTrailer(form);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        var movie = new Movie { CreatedAt = clock.Now };
        Apply(movie, form, trailerId);
        if (!await TrySaveImagesAsync(movie, form, cancellationToken))
        {
            return View("Form", form);
        }

        db.Movies.Add(movie);
        await db.SaveChangesAsync(cancellationToken);
        Success($"{movie.Title} added.");
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var movie = await db.Movies.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (movie is null)
        {
            return NotFound();
        }

        return View("Form", new MovieFormModel
        {
            Id = movie.Id,
            Title = movie.Title,
            Description = movie.Description,
            Language = movie.Language,
            Genres = movie.Genres,
            DurationMinutes = movie.DurationMinutes,
            Certificate = movie.Certificate,
            ReleaseDate = movie.ReleaseDate,
            TrailerUrl = movie.TrailerYouTubeId is null ? null : $"https://www.youtube.com/watch?v={movie.TrailerYouTubeId}",
            CurrentPosterPath = movie.PosterPath,
            CurrentBackdropPath = movie.BackdropPath,
            ImageCredit = movie.ImageCredit,
            IsActive = movie.IsActive,
        });
    }

    [HttpPost]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<IActionResult> Edit(int id, MovieFormModel form, CancellationToken cancellationToken)
    {
        var movie = await db.Movies.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (movie is null)
        {
            return NotFound();
        }

        form.Id = id;
        form.CurrentPosterPath = movie.PosterPath;
        form.CurrentBackdropPath = movie.BackdropPath;
        var trailerId = ValidateTrailer(form);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        var (oldPoster, oldBackdrop) = (movie.PosterPath, movie.BackdropPath);
        Apply(movie, form, trailerId);
        if (form.Poster is null && form.RemovePoster) movie.PosterPath = null;
        if (form.Backdrop is null && form.RemoveBackdrop) movie.BackdropPath = null;
        if (!await TrySaveImagesAsync(movie, form, cancellationToken))
        {
            return View("Form", form);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (oldPoster != movie.PosterPath) images.Delete(oldPoster);
        if (oldBackdrop != movie.BackdropPath) images.Delete(oldBackdrop);

        Success($"{movie.Title} updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var movie = await db.Movies.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (movie is null)
        {
            return NotFound();
        }

        if (await db.Shows.AnyAsync(s => s.MovieId == id, cancellationToken))
        {
            Error($"{movie.Title} has shows (scheduled or past) and can't be deleted. Mark it inactive to hide it instead.");
            return RedirectToAction(nameof(Index));
        }

        await db.Reviews.Where(r => r.MovieId == id).ExecuteDeleteAsync(cancellationToken);
        db.Movies.Remove(movie);
        await db.SaveChangesAsync(cancellationToken);
        images.Delete(movie.PosterPath);
        images.Delete(movie.BackdropPath);
        Success($"{movie.Title} deleted.");
        return RedirectToAction(nameof(Index));
    }

    private string? ValidateTrailer(MovieFormModel form)
    {
        if (!YouTube.TryGetVideoId(form.TrailerUrl, out var videoId))
        {
            ModelState.AddModelError(nameof(form.TrailerUrl), "Paste a YouTube link (watch, youtu.be, embed or shorts) or leave it empty.");
        }

        return videoId;
    }

    private static void Apply(Movie movie, MovieFormModel form, string? trailerId)
    {
        movie.Title = form.Title.Trim();
        movie.Description = form.Description.Trim();
        movie.Language = form.Language.Trim();
        movie.Genres = string.Join(", ", form.Genres.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        movie.DurationMinutes = form.DurationMinutes;
        movie.Certificate = form.Certificate;
        movie.ReleaseDate = form.ReleaseDate.Date;
        movie.TrailerYouTubeId = trailerId;
        movie.ImageCredit = string.IsNullOrWhiteSpace(form.ImageCredit) ? null : form.ImageCredit.Trim();
        movie.IsActive = form.IsActive;
    }

    private async Task<bool> TrySaveImagesAsync(Movie movie, MovieFormModel form, CancellationToken cancellationToken)
    {
        if (form.Poster is not null)
        {
            var (path, error) = await images.SaveAsync(form.Poster, MovieImageKind.Poster, cancellationToken);
            if (error is not null)
            {
                ModelState.AddModelError(nameof(form.Poster), error);
                return false;
            }

            movie.PosterPath = path;
        }

        if (form.Backdrop is not null)
        {
            var (path, error) = await images.SaveAsync(form.Backdrop, MovieImageKind.Backdrop, cancellationToken);
            if (error is not null)
            {
                images.Delete(form.Poster is not null ? movie.PosterPath : null); // don't leave a half-saved upload behind
                ModelState.AddModelError(nameof(form.Backdrop), error);
                return false;
            }

            movie.BackdropPath = path;
        }

        return true;
    }
}
