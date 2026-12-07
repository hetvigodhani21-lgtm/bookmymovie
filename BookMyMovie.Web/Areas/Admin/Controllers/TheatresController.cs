using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class TheatresController(AppDbContext db, IAppClock clock) : AdminControllerBase
{
    public async Task<IActionResult> Index(int? cityId, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = db.Theatres.AsNoTracking();
        if (cityId is not null)
        {
            query = query.Where(t => t.CityId == cityId);
        }

        var theatres = await query
            .OrderBy(t => t.City.Name).ThenBy(t => t.Name)
            .Select(t => new TheatreRow(t.Id, t.Name, t.City.Name, t.Address, t.IsActive, t.Screens.Count))
            .ToPagedResultAsync(page, PageSize, cancellationToken);

        ViewBag.CityId = cityId;
        ViewBag.Cities = await CityOptionsAsync(cityId, cancellationToken);
        return View(theatres);
    }

    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var theatre = await db.Theatres.AsNoTracking().Include(t => t.City).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (theatre is null)
        {
            return NotFound();
        }

        var now = clock.Now;
        var screens = await db.Screens.AsNoTracking()
            .Where(s => s.TheatreId == id)
            .OrderBy(s => s.Name)
            .Select(s => new ScreenRow(s.Id, s.Name, s.Rows, s.SeatsPerRow, s.Seats.Count, s.Shows.Count, s.Shows.Count(sh => !sh.IsCancelled && sh.StartTime > now)))
            .ToListAsync(cancellationToken);

        return View(new TheatreDetailsViewModel { Theatre = theatre, Screens = screens });
    }

    public async Task<IActionResult> Create(int? cityId, CancellationToken cancellationToken) =>
        View("Form", new TheatreFormModel { CityId = cityId, Cities = await CityOptionsAsync(cityId, cancellationToken) });

    [HttpPost]
    public async Task<IActionResult> Create(TheatreFormModel form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            form.Cities = await CityOptionsAsync(form.CityId, cancellationToken);
            return View("Form", form);
        }

        var theatre = new Theatre { CityId = form.CityId!.Value, Name = form.Name.Trim(), Address = form.Address.Trim(), IsActive = form.IsActive };
        db.Theatres.Add(theatre);
        await db.SaveChangesAsync(cancellationToken);
        Success($"Theatre {theatre.Name} added. Now add its screens.");
        return RedirectToAction(nameof(Details), new { id = theatre.Id });
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var theatre = await db.Theatres.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (theatre is null)
        {
            return NotFound();
        }

        return View("Form", new TheatreFormModel
        {
            Id = theatre.Id,
            CityId = theatre.CityId,
            Name = theatre.Name,
            Address = theatre.Address,
            IsActive = theatre.IsActive,
            Cities = await CityOptionsAsync(theatre.CityId, cancellationToken),
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, TheatreFormModel form, CancellationToken cancellationToken)
    {
        var theatre = await db.Theatres.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (theatre is null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            form.Id = id;
            form.Cities = await CityOptionsAsync(form.CityId, cancellationToken);
            return View("Form", form);
        }

        theatre.CityId = form.CityId!.Value;
        theatre.Name = form.Name.Trim();
        theatre.Address = form.Address.Trim();
        theatre.IsActive = form.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        Success($"Theatre {theatre.Name} updated.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var theatre = await db.Theatres.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (theatre is null)
        {
            return NotFound();
        }

        if (await db.Screens.AnyAsync(s => s.TheatreId == id, cancellationToken))
        {
            Error($"{theatre.Name} still has screens. Delete them first, or mark the theatre inactive instead.");
            return RedirectToAction(nameof(Details), new { id });
        }

        db.Theatres.Remove(theatre);
        await db.SaveChangesAsync(cancellationToken);
        Success($"Theatre {theatre.Name} deleted.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<List<SelectListItem>> CityOptionsAsync(int? selected, CancellationToken cancellationToken) =>
        await db.Cities.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == selected))
            .ToListAsync(cancellationToken);
}
