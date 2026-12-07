using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class ReviewsController(AppDbContext db) : AdminControllerBase
{
    public async Task<IActionResult> Index(int? movieId, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = db.Reviews.AsNoTracking();
        if (movieId is not null)
        {
            query = query.Where(r => r.MovieId == movieId);
        }

        var reviews = await query
            .OrderByDescending(r => r.UpdatedAt)
            .Select(r => new ReviewRow(r.Id, r.MovieId, r.Movie.Title, r.User.FullName, r.User.Email ?? string.Empty, r.Rating, r.Comment, r.UpdatedAt))
            .ToPagedResultAsync(page, PageSize, cancellationToken);

        return View(new ReviewListViewModel
        {
            Reviews = reviews,
            MovieId = movieId,
            Movies = await db.Movies.AsNoTracking().OrderBy(m => m.Title)
                .Select(m => new SelectListItem(m.Title, m.Id.ToString(), m.Id == movieId)).ToListAsync(cancellationToken),
        });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, int? movieId, CancellationToken cancellationToken)
    {
        var deleted = await db.Reviews.Where(r => r.Id == id).ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            return NotFound();
        }

        Success("Review removed.");
        return RedirectToAction(nameof(Index), new { movieId });
    }
}
