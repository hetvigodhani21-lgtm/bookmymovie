using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookMyMovie.Web.Controllers;

[Authorize]
[Route("shows")]
public class ShowsController(SeatReservationService seats) : Controller
{
    [HttpGet("{id:int}/seats")]
    public async Task<IActionResult> Seats(int id, CancellationToken cancellationToken)
    {
        var model = await seats.GetSeatMapAsync(id, User.GetUserId(), cancellationToken);
        return model is null ? NotFound() : View(model);
    }
}
