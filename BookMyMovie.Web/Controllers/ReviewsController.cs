using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Controllers;

[Authorize]
[Route("reviews")]
public class ReviewsController(AppDbContext db, IAppClock clock) : Controller
{
    [HttpPost("")]
    public async Task<IActionResult> Save(ReviewFormViewModel form, CancellationToken cancellationToken)
    {
        if (!await db.Movies.AnyAsync(m => m.Id == form.MovieId && m.IsActive, cancellationToken))
        {
            return NotFound();
        }

        var backToReviews = Redirect($"/movies/{form.MovieId}#reviews");
        if (!ModelState.IsValid)
        {
            TempData[Flash.Error] = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault()
                                    ?? "Please check your review.";
            return backToReviews;
        }

        var userId = User.GetRequiredUserId();
        var now = clock.Now;
        var comment = string.IsNullOrWhiteSpace(form.Comment) ? null : form.Comment.Trim();
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.MovieId == form.MovieId && r.UserId == userId, cancellationToken);
        if (review is null)
        {
            db.Reviews.Add(new Review
            {
                MovieId = form.MovieId,
                UserId = userId,
                Rating = form.Rating,
                Comment = comment,
                CreatedAt = now,
                UpdatedAt = now,
            });
            TempData[Flash.Success] = "Thanks for rating this movie!";
        }
        else
        {
            review.Rating = form.Rating;
            review.Comment = comment;
            review.UpdatedAt = now;
            TempData[Flash.Success] = "Your review has been updated.";
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (MySqlErrors.IsDuplicateKey(ex))
        {
            // A double-submitted form; the first request already saved the review.
        }

        return backToReviews;
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var userId = User.GetRequiredUserId();
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId, cancellationToken);
        if (review is null)
        {
            return NotFound();
        }

        db.Reviews.Remove(review);
        await db.SaveChangesAsync(cancellationToken);
        TempData[Flash.Success] = "Your review has been deleted.";
        return Redirect($"/movies/{review.MovieId}#reviews");
    }
}
