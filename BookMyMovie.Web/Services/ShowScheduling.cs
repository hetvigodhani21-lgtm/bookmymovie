using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Services;

public static class ShowScheduling
{
    /// <summary>Minutes kept free after each show for cleaning and the next audience to enter.</summary>
    public const int CleaningBufferMinutes = 15;

    public static DateTime CalculateEndTime(DateTime start, int durationMinutes) =>
        start.AddMinutes(durationMinutes + CleaningBufferMinutes);

    /// <summary>Returns the first non-cancelled show on the screen whose time window overlaps [start, end).</summary>
    public static Task<Show?> FindOverlapAsync(
        AppDbContext db, int screenId, DateTime start, DateTime end, int? ignoreShowId, CancellationToken cancellationToken = default) =>
        db.Shows.AsNoTracking()
            .Include(s => s.Movie)
            .Where(s => s.ScreenId == screenId && !s.IsCancelled && s.StartTime < end && start < s.EndTime)
            .Where(s => ignoreShowId == null || s.Id != ignoreShowId)
            .OrderBy(s => s.StartTime)
            .FirstOrDefaultAsync(cancellationToken);
}
