using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

[Index(nameof(ScreenId), nameof(StartTime))]
[Index(nameof(StartTime))]
public class Show
{
    public int Id { get; set; }

    public int MovieId { get; set; }

    public Movie Movie { get; set; } = null!;

    public int ScreenId { get; set; }

    public Screen Screen { get; set; } = null!;

    public DateTime StartTime { get; set; }

    /// <summary>Start time plus the movie's runtime and a cleaning buffer; used for overlap checks.</summary>
    public DateTime EndTime { get; set; }

    public decimal RegularPrice { get; set; }

    public decimal PremiumPrice { get; set; }

    public decimal ReclinerPrice { get; set; }

    public bool IsCancelled { get; set; }

    public DateTime? CancelledAt { get; set; }

    [MaxLength(250)]
    public string? CancellationReason { get; set; }

    public ICollection<Booking> Bookings { get; set; } = new List<Booking>();

    public ICollection<SeatReservation> Reservations { get; set; } = new List<SeatReservation>();

    public decimal PriceFor(SeatCategory category) => category switch
    {
        SeatCategory.Recliner => ReclinerPrice,
        SeatCategory.Premium => PremiumPrice,
        _ => RegularPrice,
    };
}
