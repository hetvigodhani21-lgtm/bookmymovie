using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Models;

/// <summary>One payment attempt: a single gateway order created when the customer clicks "Pay".</summary>
[Index(nameof(RazorpayOrderId), IsUnique = true)]
[Index(nameof(RazorpayPaymentId), IsUnique = true)]
[Index(nameof(Status), nameof(CreatedAt))]
[Index(nameof(RefundStatus))]
public class Payment
{
    public int Id { get; set; }

    public int BookingId { get; set; }

    public Booking Booking { get; set; } = null!;

    /// <summary>Gateway that handled the order ("Razorpay", or "Fake" in development).</summary>
    [MaxLength(20)]
    public string Provider { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? RazorpayOrderId { get; set; }

    [MaxLength(40)]
    public string? RazorpayPaymentId { get; set; }

    public decimal Amount { get; set; }

    public PaymentStatus Status { get; set; }

    [MaxLength(30)]
    public string? Method { get; set; }

    [MaxLength(500)]
    public string? LastError { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? CapturedAt { get; set; }

    public RefundStatus RefundStatus { get; set; }

    public decimal RefundAmount { get; set; }

    [MaxLength(40)]
    public string? RazorpayRefundId { get; set; }

    public int RefundAttempts { get; set; }

    public DateTime? RefundRequestedAt { get; set; }

    public DateTime? RefundedAt { get; set; }

    [MaxLength(500)]
    public string? RefundError { get; set; }
}
