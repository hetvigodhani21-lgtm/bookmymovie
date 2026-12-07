using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BookMyMovie.Web.Controllers;

public class CityController(CityContext cityContext) : Controller
{
    [HttpPost("/city")]
    public async Task<IActionResult> Set(int cityId, string? returnUrl, CancellationToken cancellationToken)
    {
        var cities = await cityContext.GetCitiesAsync(cancellationToken);
        if (cities.Any(c => c.Id == cityId))
        {
            cityContext.SetCurrentCity(cityId);
        }

        return LocalRedirect(!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }
}
