using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class CitiesController(AppDbContext db, IMemoryCache cache) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var cities = await db.Cities.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CityRow(c.Id, c.Name, c.State, c.IsActive, c.Theatres.Count))
            .ToListAsync(cancellationToken);
        return View(cities);
    }

    public IActionResult Create() => View("Form", new CityFormModel());

    [HttpPost]
    public async Task<IActionResult> Create(CityFormModel form, CancellationToken cancellationToken)
    {
        await ValidateUniqueNameAsync(form, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        db.Cities.Add(new City { Name = form.Name.Trim(), State = form.State.Trim(), IsActive = form.IsActive });
        await db.SaveChangesAsync(cancellationToken);
        CityContext.InvalidateCache(cache);
        Success($"City {form.Name.Trim()} added.");
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var city = await db.Cities.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        return city is null
            ? NotFound()
            : View("Form", new CityFormModel { Id = city.Id, Name = city.Name, State = city.State, IsActive = city.IsActive });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, CityFormModel form, CancellationToken cancellationToken)
    {
        var city = await db.Cities.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (city is null)
        {
            return NotFound();
        }

        form.Id = id;
        await ValidateUniqueNameAsync(form, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        city.Name = form.Name.Trim();
        city.State = form.State.Trim();
        city.IsActive = form.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        CityContext.InvalidateCache(cache);
        Success($"City {city.Name} updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var city = await db.Cities.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (city is null)
        {
            return NotFound();
        }

        if (await db.Theatres.AnyAsync(t => t.CityId == id, cancellationToken))
        {
            Error($"{city.Name} still has theatres. Remove them first, or mark the city inactive instead.");
            return RedirectToAction(nameof(Index));
        }

        db.Cities.Remove(city);
        await db.SaveChangesAsync(cancellationToken);
        CityContext.InvalidateCache(cache);
        Success($"City {city.Name} deleted.");
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateUniqueNameAsync(CityFormModel form, CancellationToken cancellationToken)
    {
        var name = form.Name?.Trim() ?? string.Empty;
        if (await db.Cities.AnyAsync(c => c.Name == name && c.Id != form.Id, cancellationToken))
        {
            ModelState.AddModelError(nameof(form.Name), "A city with this name already exists.");
        }
    }
}
