using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BookMyMovie.Web.Controllers;

[Route("movies")]
public class MoviesController(CatalogService catalog, CityContext cityContext) : Controller
{
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var city = await cityContext.GetCurrentCityAsync(cancellationToken);
        var model = await catalog.GetMovieDetailsAsync(id, city, User.GetUserId(), cancellationToken);
        return model is null ? NotFound() : View(model);
    }

    [HttpGet("{id:int}/showtimes")]
    public async Task<IActionResult> Showtimes(int id, DateTime? date, CancellationToken cancellationToken)
    {
        var city = await cityContext.GetCurrentCityAsync(cancellationToken);
        var model = await catalog.GetShowtimesAsync(id, city, date, cancellationToken);
        return model is null ? NotFound() : View(model);
    }
}
