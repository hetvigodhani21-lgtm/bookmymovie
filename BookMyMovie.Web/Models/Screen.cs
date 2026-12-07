using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

/// <summary>
/// An auditorium. The layout settings are kept so the admin form can show and regenerate them;
/// the actual seats live in <see cref="Seats"/>.
/// </summary>
[Index(nameof(TheatreId), nameof(Name), IsUnique = true)]
public class Screen
{
    public int Id { get; set; }

    public int TheatreId { get; set; }

    public Theatre Theatre { get; set; } = null!;

    [MaxLength(50)]
    public string Name { get; set; } = string.Empty;

    public int Rows { get; set; }

    public int SeatsPerRow { get; set; }

    /// <summary>Number of rows at the back of the hall that are recliners.</summary>
    public int ReclinerRows { get; set; }

    /// <summary>Number of rows in front of the recliners that are premium.</summary>
    public int PremiumRows { get; set; }

    /// <summary>Seat number after which an aisle gap is drawn (0 = no aisle).</summary>
    public int AisleAfter { get; set; }

    public ICollection<Seat> Seats { get; set; } = new List<Seat>();

    public ICollection<Show> Shows { get; set; } = new List<Show>();
}
