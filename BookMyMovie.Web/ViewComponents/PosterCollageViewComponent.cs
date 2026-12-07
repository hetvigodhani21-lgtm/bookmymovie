using BookMyMovie.Web.Data;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BookMyMovie.Web.ViewComponents;

/// <summary>Decorative wall of current posters used beside the sign-in and registration forms.</summary>
public sealed class PosterCollageViewComponent(AppDbContext db, IMemoryCache cache) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var posters = await cache.GetOrCreateAsync("poster-collage", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            return await db.Movies.AsNoTracking()
                .Where(m => m.IsActive && m.PosterPath != null)
                .OrderByDescending(m => m.ReleaseDate)
                .Take(9)
                .Select(m => new PosterViewModel(m.Id, m.Title, m.PosterPath, null))
                .ToListAsync();
        });

        return View(posters ?? []);
    }
}
