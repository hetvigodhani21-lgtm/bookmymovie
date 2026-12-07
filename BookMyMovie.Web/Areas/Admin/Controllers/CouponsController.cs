using BookMyMovie.Web.Areas.Admin.Models;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

public class CouponsController(AppDbContext db) : AdminControllerBase
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var coupons = await db.Coupons.AsNoTracking()
            .OrderByDescending(c => c.IsActive).ThenBy(c => c.Code)
            .Select(c => new CouponRow(c.Id, c.Code, c.Description, c.DiscountType, c.DiscountValue, c.MaxDiscountAmount, c.MinOrderAmount,
                c.ValidFrom, c.ValidTo, c.UsageLimit, c.PerUserLimit, c.TimesUsed, c.IsActive))
            .ToListAsync(cancellationToken);
        return View(coupons);
    }

    public IActionResult Create() => View("Form", new CouponFormModel());

    [HttpPost]
    public async Task<IActionResult> Create(CouponFormModel form, CancellationToken cancellationToken)
    {
        await ValidateUniqueCodeAsync(form, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        var coupon = new Coupon();
        Apply(coupon, form);
        db.Coupons.Add(coupon);
        await db.SaveChangesAsync(cancellationToken);
        Success($"Coupon {coupon.Code} created.");
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        var coupon = await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (coupon is null)
        {
            return NotFound();
        }

        return View("Form", new CouponFormModel
        {
            Id = coupon.Id,
            Code = coupon.Code,
            Description = coupon.Description,
            DiscountType = coupon.DiscountType,
            DiscountValue = coupon.DiscountValue,
            MaxDiscountAmount = coupon.MaxDiscountAmount,
            MinOrderAmount = coupon.MinOrderAmount,
            ValidFrom = coupon.ValidFrom.Date,
            ValidTo = coupon.ValidTo.Date,
            UsageLimit = coupon.UsageLimit,
            PerUserLimit = coupon.PerUserLimit,
            IsActive = coupon.IsActive,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, CouponFormModel form, CancellationToken cancellationToken)
    {
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (coupon is null)
        {
            return NotFound();
        }

        form.Id = id;
        await ValidateUniqueCodeAsync(form, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View("Form", form);
        }

        Apply(coupon, form);
        await db.SaveChangesAsync(cancellationToken);
        Success($"Coupon {coupon.Code} updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (coupon is null)
        {
            return NotFound();
        }

        if (await db.Bookings.AnyAsync(b => b.CouponId == id, cancellationToken))
        {
            Error($"{coupon.Code} has been used on bookings. Deactivate it instead of deleting it.");
            return RedirectToAction(nameof(Index));
        }

        db.Coupons.Remove(coupon);
        await db.SaveChangesAsync(cancellationToken);
        Success($"Coupon {coupon.Code} deleted.");
        return RedirectToAction(nameof(Index));
    }

    private static void Apply(Coupon coupon, CouponFormModel form)
    {
        coupon.Code = form.Code.Trim().ToUpperInvariant();
        coupon.Description = form.Description.Trim();
        coupon.DiscountType = form.DiscountType;
        coupon.DiscountValue = form.DiscountValue;
        coupon.MaxDiscountAmount = form.MaxDiscountAmount;
        coupon.MinOrderAmount = form.MinOrderAmount;
        coupon.ValidFrom = form.ValidFrom.Date;
        coupon.ValidTo = form.ValidTo.Date.AddDays(1).AddSeconds(-1); // inclusive end date
        coupon.UsageLimit = form.UsageLimit;
        coupon.PerUserLimit = form.PerUserLimit;
        coupon.IsActive = form.IsActive;
    }

    private async Task ValidateUniqueCodeAsync(CouponFormModel form, CancellationToken cancellationToken)
    {
        var code = form.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (await db.Coupons.AnyAsync(c => c.Code == code && c.Id != form.Id, cancellationToken))
        {
            ModelState.AddModelError(nameof(form.Code), "A coupon with this code already exists.");
        }
    }
}
