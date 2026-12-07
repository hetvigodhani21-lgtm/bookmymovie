using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

[Index(nameof(BookingReference), IsUnique = true)]
[Index(nameof(UserId), nameof(Status))]
[Index(nameof(Status), nameof(ExpiresAt))]
public class Booking
{
    public int Id { get; set; }

    [MaxLength(12)]
    public string BookingReference { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;

    public ApplicationUser User { get; set; } = null!;

    public int ShowId { get; set; }

    public Show Show { get; set; } = null!;

    public BookingStatus Status { get; set; }

    public decimal SubTotal { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal ConvenienceFee { get; set; }

    public decimal TotalAmount { get; set; }

    public int? CouponId { get; set; }

    public Coupon? Coupon { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>When the seat hold ends for the customer (the reservations get a short grace period on top).</summary>
    public DateTime ExpiresAt { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    [MaxLength(250)]
    public string? CancellationReason { get; set; }

    public DateTime? CheckedInAt { get; set; }

    public ICollection<BookingSeat> Seats { get; set; } = new List<BookingSeat>();

    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public void RecalculateTotal() => TotalAmount = SubTotal - DiscountAmount + ConvenienceFee;
}
