using System.Diagnostics;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BookMyMovie.Web.Controllers;

public class HomeController(CatalogService catalog, CityContext cityContext) : Controller
{
    [HttpGet("/")]
    public async Task<IActionResult> Index(string? language, string? genre, string? q, CancellationToken cancellationToken)
    {
        var city = await cityContext.GetCurrentCityAsync(cancellationToken);
        return View(await catalog.GetHomeAsync(city, language, genre, q, cancellationToken));
    }

    [HttpGet("/credits")]
    public async Task<IActionResult> Credits(CancellationToken cancellationToken) =>
        View(await catalog.GetImageCreditsAsync(cancellationToken));

    // Error and status pages are re-executed with the original request's method (often POST),
    // so they accept any verb and must not require an antiforgery token themselves.
    [Route("/error")]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });

    [Route("/status/{code:int}")]
    [IgnoreAntiforgeryToken]
    public IActionResult StatusCodePage(int code)
    {
        Response.StatusCode = code;
        return View("StatusCode", code);
    }
}
