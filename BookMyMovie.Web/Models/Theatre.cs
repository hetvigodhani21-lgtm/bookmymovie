using System.ComponentModel.DataAnnotations;

namespace BookMyMovie.Web.Models;

public class Theatre
{
    public int Id { get; set; }

    public int CityId { get; set; }

    public City City { get; set; } = null!;

    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(250)]
    public string Address { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public ICollection<Screen> Screens { get; set; } = new List<Screen>();
}
