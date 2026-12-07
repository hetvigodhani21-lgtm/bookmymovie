using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class DashboardController(AppDbContext db, IAppClock clock) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var today = clock.Today;
        var weekStart = today.AddDays(-6);
        var dayAhead = now.AddHours(24);

        var confirmedThisWeek = await db.Bookings.AsNoTracking()
            .Where(b => b.Status == BookingStatus.Confirmed && b.ConfirmedAt >= weekStart)
            .Select(b => new { ConfirmedAt = b.ConfirmedAt!.Value, b.TotalAmount, Tickets = b.Seats.Count, b.Show.Movie.Title })
            .ToListAsync(cancellationToken);

        var daily = Enumerable.Range(0, 7)
            .Select(offset => weekStart.AddDays(offset))
            .Select(day =>
            {
                var bookings = confirmedThisWeek.Where(b => b.ConfirmedAt.Date == day).ToList();
                return new DailyRevenue(day, bookings.Sum(b => b.TotalAmount), bookings.Count);
            })
            .ToList();

        var todays = confirmedThisWeek.Where(b => b.ConfirmedAt >= today).ToList();

        var upcoming = await db.Shows.AsNoTracking()
            .Where(s => !s.IsCancelled && s.StartTime > now && s.StartTime <= dayAhead)
            .Select(s => new
            {
                Capacity = s.Screen.Seats.Count(),
                Booked = s.Reservations.Count(r => r.Status == ReservationStatus.Booked),
            })
            .ToListAsync(cancellationToken);

        var refunds = await db.Payments.AsNoTracking()
            .Where(p => p.RefundStatus == RefundStatus.Pending || p.RefundStatus == RefundStatus.Failed)
            .GroupBy(p => p.RefundStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var recent = await db.Bookings.AsNoTracking()
            .Where(b => b.Status != BookingStatus.PendingPayment)
            .OrderByDescending(b => b.CreatedAt)
            .Take(8)
            .Select(BookingsController.ToRow)
            .ToListAsync(cancellationToken);

        return View(new DashboardViewModel
        {
            BookingsToday = todays.Count,
            TicketsToday = todays.Sum(b => b.Tickets),
            RevenueToday = todays.Sum(b => b.TotalAmount),
            RevenueLast7Days = confirmedThisWeek.Sum(b => b.TotalAmount),
            ShowsNext24Hours = upcoming.Count,
            SeatsBookedNext24Hours = upcoming.Sum(s => s.Booked),
            SeatCapacityNext24Hours = upcoming.Sum(s => s.Capacity),
            PendingRefunds = refunds.FirstOrDefault(r => r.Status == RefundStatus.Pending)?.Count ?? 0,
            FailedRefunds = refunds.FirstOrDefault(r => r.Status == RefundStatus.Failed)?.Count ?? 0,
            Daily = daily,
            TopMovies = confirmedThisWeek
                .GroupBy(b => b.Title)
                .Select(g => new TopMovie(g.Key, g.Sum(b => b.Tickets), g.Sum(b => b.TotalAmount)))
                .OrderByDescending(m => m.Revenue)
                .Take(5)
                .ToList(),
            RecentBookings = recent,
        });
    }
}
