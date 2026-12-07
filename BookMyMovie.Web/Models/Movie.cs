using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookMyMovie.Web.Models;

public class Movie
{
    public int Id { get; set; }

    [MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Language { get; set; } = string.Empty;

    /// <summary>Comma-separated genre names (MariaDB 10.4 has no JSON_TABLE, so no JSON columns).</summary>
    [MaxLength(100)]
    public string Genres { get; set; } = string.Empty;

    public int DurationMinutes { get; set; }

    /// <summary>CBFC certificate: U, UA or A.</summary>
    [MaxLength(5)]
    public string Certificate { get; set; } = "UA";

    [Column(TypeName = "date")]
    public DateTime ReleaseDate { get; set; }

    /// <summary>Web path of the 2:3 poster (e.g. /uploads/posters/abc.jpg); null shows a generated placeholder.</summary>
    [MaxLength(200)]
    public string? PosterPath { get; set; }

    /// <summary>Web path of a wide 16:9 image shown behind the movie's hero sections.</summary>
    [MaxLength(200)]
    public string? BackdropPath { get; set; }

    /// <summary>Credit for the artwork, shown on the photo credits page (e.g. "Photo by … on Pexels").</summary>
    [MaxLength(300)]
    public string? ImageCredit { get; set; }

    [MaxLength(20)]
    public string? TrailerYouTubeId { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public ICollection<Show> Shows { get; set; } = new List<Show>();

    public ICollection<Review> Reviews { get; set; } = new List<Review>();

    public string[] GetGenres() =>
        Genres.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
