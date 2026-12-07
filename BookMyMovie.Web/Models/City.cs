using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

[Index(nameof(Name), IsUnique = true)]
public class City
{
    public int Id { get; set; }

    [MaxLength(60)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(60)]
    public string State { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public ICollection<Theatre> Theatres { get; set; } = new List<Theatre>();
}
