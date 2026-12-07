using System.ComponentModel.DataAnnotations;

namespace BookMyMovie.Web.Models;

/// <summary>Immutable line item: which seat a booking covered and what it cost at the time.</summary>
public class BookingSeat
{
    public int Id { get; set; }

    public int BookingId { get; set; }

    public Booking Booking { get; set; } = null!;

    public int SeatId { get; set; }

    public Seat Seat { get; set; } = null!;

    [MaxLength(5)]
    public string SeatLabel { get; set; } = string.Empty;

    public SeatCategory Category { get; set; }

    public decimal Price { get; set; }
}
