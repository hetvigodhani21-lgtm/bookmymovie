using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Options;
using BookMyMovie.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookMyMovie.Web.Services;

public sealed record HoldResult(bool Succeeded, string? BookingReference, string? Error)
{
    public static HoldResult Ok(string reference) => new(true, reference, null);

    public static HoldResult Fail(string error) => new(false, null, error);
}

/// <summary>Seat maps and the seat-hold lifecycle (hold, release, expiry).</summary>
public sealed class SeatReservationService(
    AppDbContext db,
    IAppClock clock,
    IOptions<BookingOptions> options,
    ILogger<SeatReservationService> logger)
{
    public async Task<SeatMapViewModel?> GetSeatMapAsync(int showId, string? userId, CancellationToken cancellationToken)
    {
        var now = clock.Now;
        var show = await db.Shows.AsNoTracking()
            .Include(s => s.Movie)
            .Include(s => s.Screen).ThenInclude(s => s.Theatre)
            .FirstOrDefaultAsync(s => s.Id == showId, cancellationToken);
        if (show is null)
        {
            return null;
        }

        var seats = await db.Seats.AsNoTracking().Where(s => s.ScreenId == show.ScreenId).ToListAsync(cancellationToken);
        var reservations = await db.SeatReservations.AsNoTracking()
            .Where(r => r.ShowId == showId && (r.Status == ReservationStatus.Booked || r.HeldUntil > now))
            .Select(r => new { r.SeatId, r.Status, r.BookingId })
            .ToDictionaryAsync(r => r.SeatId, cancellationToken);

        // Seats in the customer's own unpaid hold are shown as selected so they can adjust the selection.
        var myPendingBookings = userId is null
            ? []
            : await db.Bookings.AsNoTracking()
                .Where(b => b.ShowId == showId && b.UserId == userId && b.Status == BookingStatus.PendingPayment)
                .Select(b => b.Id)
                .ToHashSetAsync(cancellationToken);

        SeatCellViewModel ToCell(Seat seat)
        {
            if (!reservations.TryGetValue(seat.Id, out var reservation))
            {
                return new SeatCellViewModel(seat.Id, seat.Number, seat.Label, SeatState.Available, false);
            }

            if (reservation.Status == ReservationStatus.Held && myPendingBookings.Contains(reservation.BookingId))
            {
                return new SeatCellViewModel(seat.Id, seat.Number, seat.Label, SeatState.Available, true);
            }

            var state = reservation.Status == ReservationStatus.Booked ? SeatState.Booked : SeatState.Held;
            return new SeatCellViewModel(seat.Id, seat.Number, seat.Label, state, false);
        }

        var sections = seats
            .GroupBy(s => s.Category)
            .OrderByDescending(g => g.Key) // recliners at the back (top of the map), regular near the screen
            .Select(category => new SeatSectionViewModel(
                category.Key,
                SeatLayout.DisplayName(category.Key),
                show.PriceFor(category.Key),
                category
                    .GroupBy(s => s.Row)
                    .OrderByDescending(row => row.Key, StringComparer.Ordinal)
                    .Select(row => new SeatRowViewModel(row.Key, row.OrderBy(s => s.Number).Select(ToCell).ToList()))
                    .ToList()))
            .ToList();

        string? closedReason = show.IsCancelled ? "This show has been cancelled."
            : !show.Screen.Theatre.IsActive ? "This cinema is not taking bookings right now."
            : show.StartTime <= now ? "Bookings for this show have closed."
            : null;

        return new SeatMapViewModel
        {
            ShowId = show.Id,
            MovieId = show.MovieId,
            MovieTitle = show.Movie.Title,
            Certificate = show.Movie.Certificate,
            Language = show.Movie.Language,
            TheatreName = show.Screen.Theatre.Name,
            TheatreAddress = show.Screen.Theatre.Address,
            ScreenName = show.Screen.Name,
            StartTime = show.StartTime,
            PosterPath = show.Movie.PosterPath,
            BackdropPath = show.Movie.BackdropPath,
            IsBookable = closedReason is null,
            ClosedReason = closedReason,
            MaxSeats = options.Value.MaxSeats,
            ConvenienceFeePerTicket = options.Value.ConvenienceFeePerTicket,
            AisleAfter = show.Screen.AisleAfter,
            AvailableCount = seats.Count - reservations.Count,
            Sections = sections,
        };
    }

    public async Task<HoldResult> HoldAsync(
        string userId, int showId, IReadOnlyCollection<int> requestedSeatIds, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var seatIds = requestedSeatIds.Distinct().ToList();
        if (seatIds.Count == 0)
        {
            return HoldResult.Fail("Please select at least one seat.");
        }

        if (seatIds.Count > settings.MaxSeats)
        {
            return HoldResult.Fail($"You can book up to {settings.MaxSeats} seats at a time.");
        }

        var now = clock.Now;
        var show = await db.Shows.AsNoTracking()
            .Include(s => s.Screen).ThenInclude(s => s.Theatre)
            .FirstOrDefaultAsync(s => s.Id == showId, cancellationToken);
        if (show is null || show.IsCancelled || !show.Screen.Theatre.IsActive || show.StartTime <= now)
        {
            return HoldResult.Fail("This show is no longer open for booking.");
        }

        var seats = await db.Seats.AsNoTracking()
            .Where(s => s.ScreenId == show.ScreenId && seatIds.Contains(s.Id))
            .ToListAsync(cancellationToken);
        if (seats.Count != seatIds.Count)
        {
            return HoldResult.Fail("Some of the selected seats are not part of this screen.");
        }

        var pendingElsewhere = await db.Bookings.CountAsync(
            b => b.UserId == userId && b.ShowId != showId && b.Status == BookingStatus.PendingPayment && b.ExpiresAt > now,
            cancellationToken);
        if (pendingElsewhere >= settings.MaxPendingPerUser)
        {
            return HoldResult.Fail("You already have several bookings waiting for payment. Please complete or release one of them first.");
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await TryHoldAsync(userId, show, seats, cancellationToken);
            }
            catch (Exception ex) when (MySqlErrors.IsDuplicateKey(ex))
            {
                // The explicit conflict check should catch this first; the primary key is the safety net.
                db.ChangeTracker.Clear();
                return HoldResult.Fail("Sorry, one or more of those seats were just taken by someone else. Please choose again.");
            }
            catch (Exception ex) when (MySqlErrors.IsLockConflict(ex))
            {
                db.ChangeTracker.Clear();
                if (attempt >= 2)
                {
                    logger.LogWarning(ex, "Seat hold for show {ShowId} failed after retrying a lock conflict", showId);
                    return HoldResult.Fail("Lots of people are booking this show right now. Please try again.");
                }
            }
        }
    }

    private async Task<HoldResult> TryHoldAsync(string userId, Show show, List<Seat> seats, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var seatIds = seats.Select(s => s.Id).ToList();

        await using var transaction = await db.BeginShowTransactionAsync(show.Id, cancellationToken);
        var now = clock.Now;

        // A new selection replaces the customer's earlier unpaid hold for the same show.
        var previous = await db.Bookings
            .Where(b => b.UserId == userId && b.ShowId == show.Id && b.Status == BookingStatus.PendingPayment)
            .Select(b => b.Id)
            .ToListAsync(cancellationToken);
        if (previous.Count > 0)
        {
            await db.SeatReservations
                .Where(r => previous.Contains(r.BookingId) && r.Status == ReservationStatus.Held)
                .ExecuteDeleteAsync(cancellationToken);
            await db.Bookings
                .Where(b => previous.Contains(b.Id))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(b => b.Status, BookingStatus.Expired)
                    .SetProperty(b => b.CancellationReason, "Replaced by a new seat selection"), cancellationToken);
        }

        // Holds that have run out no longer block anyone.
        await db.SeatReservations
            .Where(r => r.ShowId == show.Id && seatIds.Contains(r.SeatId) && r.Status == ReservationStatus.Held && r.HeldUntil < now)
            .ExecuteDeleteAsync(cancellationToken);

        var takenSeatIds = await db.SeatReservations
            .Where(r => r.ShowId == show.Id && seatIds.Contains(r.SeatId))
            .Select(r => r.SeatId)
            .ToListAsync(cancellationToken);
        if (takenSeatIds.Count > 0)
        {
            // Rolling back also restores the customer's previous hold.
            var labels = seats.Where(s => takenSeatIds.Contains(s.Id)).OrderBy(s => s.Row).ThenBy(s => s.Number).Select(s => s.Label);
            var verb = takenSeatIds.Count == 1 ? "was" : "were";
            return HoldResult.Fail($"Sorry, {string.Join(", ", labels)} {verb} just taken by someone else. Please choose other seats.");
        }

        var booking = new Booking
        {
            BookingReference = await NewReferenceAsync(cancellationToken),
            UserId = userId,
            ShowId = show.Id,
            Status = BookingStatus.PendingPayment,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(settings.HoldMinutes),
        };

        foreach (var seat in seats.OrderBy(s => s.Row).ThenBy(s => s.Number))
        {
            booking.Seats.Add(new BookingSeat
            {
                SeatId = seat.Id,
                SeatLabel = seat.Label,
                Category = seat.Category,
                Price = show.PriceFor(seat.Category),
            });
        }

        booking.SubTotal = booking.Seats.Sum(s => s.Price);
        booking.ConvenienceFee = settings.ConvenienceFeePerTicket * seats.Count;
        booking.RecalculateTotal();
        db.Bookings.Add(booking);

        var heldUntil = booking.ExpiresAt.AddMinutes(settings.GraceMinutes);
        foreach (var seat in seats)
        {
            db.SeatReservations.Add(new SeatReservation
            {
                ShowId = show.Id,
                SeatId = seat.Id,
                Booking = booking,
                Status = ReservationStatus.Held,
                HeldUntil = heldUntil,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Held {Count} seats for show {ShowId} as booking {Reference}", seats.Count, show.Id, booking.BookingReference);
        return HoldResult.Ok(booking.BookingReference);
    }

    /// <summary>Gives up the customer's unpaid hold. Returns the show id so the caller can go back to the seat map.</summary>
    public async Task<int?> ReleaseAsync(string userId, string reference, CancellationToken cancellationToken)
    {
        var booking = await db.Bookings.AsNoTracking()
            .Where(b => b.BookingReference == reference && b.UserId == userId)
            .Select(b => new { b.Id, b.ShowId, b.Status })
            .FirstOrDefaultAsync(cancellationToken);
        if (booking is null)
        {
            return null;
        }

        if (booking.Status == BookingStatus.PendingPayment)
        {
            await using var transaction = await db.BeginShowTransactionAsync(booking.ShowId, cancellationToken);
            await db.SeatReservations
                .Where(r => r.BookingId == booking.Id && r.Status == ReservationStatus.Held)
                .ExecuteDeleteAsync(cancellationToken);
            await db.Bookings
                .Where(b => b.Id == booking.Id && b.Status == BookingStatus.PendingPayment)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(b => b.Status, BookingStatus.Expired)
                    .SetProperty(b => b.CancellationReason, "Seats released by customer"), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return booking.ShowId;
    }

    /// <summary>Background sweep: releases holds whose payment window (plus grace period) has passed.</summary>
    public async Task<int> ExpireStaleBookingsAsync(CancellationToken cancellationToken)
    {
        var cutoff = clock.Now.AddMinutes(-options.Value.GraceMinutes);
        var stale = await db.Bookings.AsNoTracking()
            .Where(b => b.Status == BookingStatus.PendingPayment && b.ExpiresAt <= cutoff)
            .OrderBy(b => b.ExpiresAt)
            .Select(b => new { b.Id, b.ShowId })
            .Take(200)
            .ToListAsync(cancellationToken);

        var expired = 0;
        foreach (var show in stale.GroupBy(b => b.ShowId))
        {
            var bookingIds = show.Select(b => b.Id).ToList();
            await using var transaction = await db.BeginShowTransactionAsync(show.Key, cancellationToken);

            // Re-check inside the lock: a payment may have confirmed one of these in the meantime.
            await db.SeatReservations
                .Where(r => bookingIds.Contains(r.BookingId) && r.Status == ReservationStatus.Held)
                .ExecuteDeleteAsync(cancellationToken);
            expired += await db.Bookings
                .Where(b => bookingIds.Contains(b.Id) && b.Status == BookingStatus.PendingPayment && b.ExpiresAt <= cutoff)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(b => b.Status, BookingStatus.Expired)
                    .SetProperty(b => b.CancellationReason, "Payment window expired"), cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        if (expired > 0)
        {
            logger.LogInformation("Expired {Count} unpaid bookings", expired);
        }

        return expired;
    }

    private async Task<string> NewReferenceAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var reference = BookingReference.Create();
            if (!await db.Bookings.AnyAsync(b => b.BookingReference == reference, cancellationToken))
            {
                return reference;
            }
        }
    }
}
