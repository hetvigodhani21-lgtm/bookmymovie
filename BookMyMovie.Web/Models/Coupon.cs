using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

[Index(nameof(Code), IsUnique = true)]
public class Coupon
{
    public int Id { get; set; }

    /// <summary>Upper-case code customers type at checkout.</summary>
    [MaxLength(20)]
    public string Code { get; set; } = string.Empty;

    [MaxLength(200)]
    public string Description { get; set; } = string.Empty;

    public DiscountType DiscountType { get; set; }

    /// <summary>Percentage (0-100) or flat rupee amount, depending on <see cref="DiscountType"/>.</summary>
    public decimal DiscountValue { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    public decimal MinOrderAmount { get; set; }

    public DateTime ValidFrom { get; set; }

    public DateTime ValidTo { get; set; }

    /// <summary>Total redemptions allowed across all customers; null means unlimited.</summary>
    public int? UsageLimit { get; set; }

    public int PerUserLimit { get; set; } = 1;

    public int TimesUsed { get; set; }

    public bool IsActive { get; set; } = true;
}
