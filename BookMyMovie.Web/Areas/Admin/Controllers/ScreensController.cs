using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class ScreensController(AppDbContext db) : AdminControllerBase
{
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var screen = await db.Screens.AsNoTracking()
            .Include(s => s.Theatre).ThenInclude(t => t.City)
            .Include(s => s.Seats)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (screen is null)
        {
            return NotFound();
        }

        var sections = screen.Seats
            .GroupBy(s => s.Category)
            .OrderByDescending(g => g.Key)
            .Select(g => new SeatSectionViewModel(
                g.Key,
                SeatLayout.DisplayName(g.Key),
                0m,
                g.GroupBy(s => s.Row)
                    .OrderByDescending(r => r.Key, StringComparer.Ordinal)
                    .Select(r => new SeatRowViewModel(r.Key, r.OrderBy(s => s.Number)
                        .Select(s => new SeatCellViewModel(s.Id, s.Number, s.Label, SeatState.Available, false))
                        .ToList()))
                    .ToList()))
            .ToList();

        var showCount = await db.Shows.CountAsync(s => s.ScreenId == id, cancellationToken);
        return View(new ScreenDetailsViewModel { Screen = screen, Sections = sections, ShowCount = showCount });
    }

    public async Task<IActionResult> Create(int theatreId, CancellationToken cancellationToken)
    {
        var theatre = await db.Theatres.AsNoTracking().FirstOrDefaultAsync(t => t.Id == theatreId, cancellationToken);
        return theatre is null
            ? NotFound()
            : View("Form", new ScreenFormModel { TheatreId = theatre.Id, TheatreName = theatre.Name, Name = await SuggestNameAsync(theatreId, cancellationToken) });
    }

    [HttpPost]
    public async Task<IActionResult> Create(ScreenFormModel form, CancellationToken cancellationToken)
    {
        var theatre = await db.Theatres.AsNoTracking().FirstOrDefaultAsync(t => t.Id == form.TheatreId, cancellationToken);
        if (theatre is null)
        {
            return NotFound();
        }

        form.TheatreName = theatre.Name;
        await ValidateUniqueNameAsync(form, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        var screen = new Screen { TheatreId = theatre.Id, Name = form.Name.Trim() };
        ApplyLayout(screen, form);
        db.Screens.Add(screen);
        await db.SaveChangesAsync(cancellationToken);
        Success($"{screen.Name} added with {screen.Seats.Count} seats.");
        return RedirectToAction(nameof(Details), new { id = screen.Id });
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var screen = await db.Screens.AsNoTracking().Include(s => s.Theatre).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (screen is null)
        {
            return NotFound();
        }

        return View("Form", new ScreenFormModel
        {
            Id = screen.Id,
            TheatreId = screen.TheatreId,
            TheatreName = screen.Theatre.Name,
            Name = screen.Name,
            Rows = screen.Rows,
            SeatsPerRow = screen.SeatsPerRow,
            ReclinerRows = screen.ReclinerRows,
            PremiumRows = screen.PremiumRows,
            AisleAfter = screen.AisleAfter,
            LayoutLocked = await db.Shows.AnyAsync(s => s.ScreenId == id, cancellationToken),
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, ScreenFormModel form, CancellationToken cancellationToken)
    {
        var screen = await db.Screens.Include(s => s.Theatre).Include(s => s.Seats).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (screen is null)
        {
            return NotFound();
        }

        form.Id = id;
        form.TheatreId = screen.TheatreId;
        form.TheatreName = screen.Theatre.Name;
        form.LayoutLocked = await db.Shows.AnyAsync(s => s.ScreenId == id, cancellationToken);
        await ValidateUniqueNameAsync(form, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        screen.Name = form.Name.Trim();
        var layoutChanged = screen.Rows != form.Rows || screen.SeatsPerRow != form.SeatsPerRow
                            || screen.ReclinerRows != form.ReclinerRows || screen.PremiumRows != form.PremiumRows;
        if (layoutChanged && form.LayoutLocked)
        {
            Error("The seat layout can't change once the screen has shows; only the name and aisle were updated.");
        }
        else if (layoutChanged)
        {
            db.Seats.RemoveRange(screen.Seats);
            screen.Seats.Clear();
            ApplyLayout(screen, form);
        }

        screen.AisleAfter = form.AisleAfter;
        await db.SaveChangesAsync(cancellationToken);
        if (!(layoutChanged && form.LayoutLocked))
        {
            Success($"{screen.Name} updated.");
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var screen = await db.Screens.Include(s => s.Seats).FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (screen is null)
        {
            return NotFound();
        }

        if (await db.Shows.AnyAsync(s => s.ScreenId == id, cancellationToken))
        {
            Error($"{screen.Name} has shows scheduled (or in its history) and can't be deleted.");
            return RedirectToAction(nameof(Details), new { id });
        }

        db.Seats.RemoveRange(screen.Seats);
        db.Screens.Remove(screen);
        await db.SaveChangesAsync(cancellationToken);
        Success($"{screen.Name} deleted.");
        return RedirectToAction("Details", "Theatres", new { id = screen.TheatreId });
    }

    private static void ApplyLayout(Screen screen, ScreenFormModel form)
    {
        screen.Rows = form.Rows;
        screen.SeatsPerRow = form.SeatsPerRow;
        screen.ReclinerRows = form.ReclinerRows;
        screen.PremiumRows = form.PremiumRows;
        screen.AisleAfter = form.AisleAfter;
        foreach (var seat in SeatLayout.Generate(form.Rows, form.SeatsPerRow, form.ReclinerRows, form.PremiumRows))
        {
            screen.Seats.Add(seat);
        }
    }

    private async Task ValidateUniqueNameAsync(ScreenFormModel form, CancellationToken cancellationToken)
    {
        var name = form.Name?.Trim() ?? string.Empty;
        if (await db.Screens.AnyAsync(s => s.TheatreId == form.TheatreId && s.Name == name && s.Id != form.Id, cancellationToken))
        {
            ModelState.AddModelError(nameof(form.Name), "This theatre already has a screen with that name.");
        }
    }

    private async Task<string> SuggestNameAsync(int theatreId, CancellationToken cancellationToken) =>
        $"Audi {await db.Screens.CountAsync(s => s.TheatreId == theatreId, cancellationToken) + 1}";
}
