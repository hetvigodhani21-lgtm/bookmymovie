using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using BookMyMovie.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Services;

public sealed record CouponEvaluation(bool IsValid, string? Error, Coupon? Coupon, decimal Discount)
{
    public static CouponEvaluation Invalid(string error) => new(false, error, null, 0m);
}

public sealed class CouponService(AppDbContext db, IAppClock clock)
{
    public async Task<CouponEvaluation> EvaluateAsync(string code, string userId, decimal subTotal, CancellationToken cancellationToken)
    {
        code = code.Trim().ToUpperInvariant();
        if (code.Length == 0)
        {
            return CouponEvaluation.Invalid("Please enter a coupon code.");
        }

        var coupon = await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, cancellationToken);
        if (coupon is null || !coupon.IsActive)
        {
            return CouponEvaluation.Invalid("This coupon code is not valid.");
        }

        var now = clock.Now;
        if (now < coupon.ValidFrom || now > coupon.ValidTo)
        {
            return CouponEvaluation.Invalid("This coupon has expired or is not active yet.");
        }

        if (subTotal < coupon.MinOrderAmount)
        {
            return CouponEvaluation.Invalid($"Add tickets worth at least {Formats.Inr(coupon.MinOrderAmount)} to use this coupon.");
        }

        if (coupon.UsageLimit is int limit && coupon.TimesUsed >= limit)
        {
            return CouponEvaluation.Invalid("This coupon has reached its usage limit.");
        }

        var usedByCustomer = await db.Bookings.CountAsync(
            b => b.UserId == userId && b.CouponId == coupon.Id && b.Status == BookingStatus.Confirmed, cancellationToken);
        if (usedByCustomer >= coupon.PerUserLimit)
        {
            return CouponEvaluation.Invalid(coupon.PerUserLimit == 1
                ? "You have already used this coupon."
                : $"You have already used this coupon {coupon.PerUserLimit} times.");
        }

        return new CouponEvaluation(true, null, coupon, CalculateDiscount(coupon, subTotal));
    }

    /// <summary>Discounts apply to the ticket subtotal only, never to the convenience fee.</summary>
    public static decimal CalculateDiscount(Coupon coupon, decimal subTotal)
    {
        var discount = coupon.DiscountType == DiscountType.Percentage
            ? decimal.Round(subTotal * coupon.DiscountValue / 100m, 2, MidpointRounding.AwayFromZero)
            : coupon.DiscountValue;

        if (coupon.MaxDiscountAmount is decimal max)
        {
            discount = Math.Min(discount, max);
        }

        return Math.Clamp(discount, 0m, subTotal);
    }

    /// <summary>A few currently usable coupons to advertise on the checkout page.</summary>
    public async Task<IReadOnlyList<CouponOfferViewModel>> GetOffersAsync(CancellationToken cancellationToken)
    {
        var now = clock.Now;
        return await db.Coupons.AsNoTracking()
            .Where(c => c.IsActive && c.ValidFrom <= now && c.ValidTo >= now && (c.UsageLimit == null || c.TimesUsed < c.UsageLimit))
            .OrderBy(c => c.Code)
            .Take(3)
            .Select(c => new CouponOfferViewModel(c.Code, c.Description))
            .ToListAsync(cancellationToken);
    }
}
