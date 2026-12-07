using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

[Index(nameof(ScreenId), nameof(Row), nameof(Number), IsUnique = true)]
public class Seat
{
    public int Id { get; set; }

    public int ScreenId { get; set; }

    public Screen Screen { get; set; } = null!;

    /// <summary>Row letter; row A is nearest the screen.</summary>
    [MaxLength(2)]
    public string Row { get; set; } = string.Empty;

    public int Number { get; set; }

    public SeatCategory Category { get; set; }

    public string Label => $"{Row}{Number}";
}
