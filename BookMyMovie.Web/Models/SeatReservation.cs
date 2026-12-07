using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

/// <summary>
/// Live lock on a seat for a show. The primary key (ShowId, SeatId) lets the database guarantee
/// that a seat is held or booked by at most one booking; rows are deleted when a seat is released.
/// </summary>
[PrimaryKey(nameof(ShowId), nameof(SeatId))]
[Index(nameof(BookingId))]
[Index(nameof(Status), nameof(HeldUntil))]
public class SeatReservation
{
    public int ShowId { get; set; }

    public Show Show { get; set; } = null!;

    public int SeatId { get; set; }

    public Seat Seat { get; set; } = null!;

    public int BookingId { get; set; }

    public Booking Booking { get; set; } = null!;

    public ReservationStatus Status { get; set; }

    /// <summary>For held seats: when another customer may take the seat. Null once booked.</summary>
    public DateTime? HeldUntil { get; set; }
}
