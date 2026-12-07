using BookMyMovie.Web.Models;

namespace BookMyMovie.Web.ViewModels;

public enum SeatState
{
    Available,
    Booked,
    Held,
}

public sealed record SeatCellViewModel(int Id, int Number, string Label, SeatState State, bool Preselected);

public sealed record SeatRowViewModel(string Row, IReadOnlyList<SeatCellViewModel> Seats);

public sealed record SeatSectionViewModel(SeatCategory Category, string Name, decimal Price, IReadOnlyList<SeatRowViewModel> Rows);

public sealed class SeatMapViewModel
{
    public required int ShowId { get; init; }
    public required int MovieId { get; init; }
    public required string MovieTitle { get; init; }
    public required string Certificate { get; init; }
    public required string Language { get; init; }
    public required string TheatreName { get; init; }
    public required string TheatreAddress { get; init; }
    public required string ScreenName { get; init; }
    public required DateTime StartTime { get; init; }
    public string? PosterPath { get; init; }
    public string? BackdropPath { get; init; }
    public required bool IsBookable { get; init; }
    public string? ClosedReason { get; init; }
    public required int MaxSeats { get; init; }
    public required decimal ConvenienceFeePerTicket { get; init; }
    public required int AisleAfter { get; init; }
    public required int AvailableCount { get; init; }
    public IReadOnlyList<SeatSectionViewModel> Sections { get; init; } = [];
    public string? Error { get; set; }
}

public sealed record PriceLineViewModel(string Category, int Count, decimal UnitPrice)
{
    public decimal Total => Count * UnitPrice;
}

public sealed record CouponOfferViewModel(string Code, string Description);

public sealed class CheckoutViewModel
{
    public required string Reference { get; init; }
    public required BookingStatus Status { get; init; }
    public required int ShowId { get; init; }
    public required int MovieId { get; init; }
    public required string MovieTitle { get; init; }
    public required string Certificate { get; init; }
    public required string Language { get; init; }
    public string? PosterPath { get; init; }
    public string? BackdropPath { get; init; }
    public required string TheatreName { get; init; }
    public required string TheatreAddress { get; init; }
    public required string ScreenName { get; init; }
    public required DateTime StartTime { get; init; }
    public IReadOnlyList<string> SeatLabels { get; init; } = [];
    public IReadOnlyList<PriceLineViewModel> PriceLines { get; init; } = [];
    public required decimal SubTotal { get; init; }
    public required decimal DiscountAmount { get; init; }
    public required decimal ConvenienceFee { get; init; }
    public required decimal TotalAmount { get; init; }
    public string? CouponCode { get; init; }
    public string? CouponDescription { get; init; }
    public IReadOnlyList<CouponOfferViewModel> Offers { get; init; } = [];
    public required DateTime ExpiresAt { get; init; }
    public required int RemainingSeconds { get; init; }
    public required string Provider { get; init; }
    public required bool GatewayConfigured { get; init; }
    public string? LastPaymentError { get; init; }

    public bool IsHoldActive => Status == BookingStatus.PendingPayment && RemainingSeconds > 0;
}

public sealed record PaymentLineViewModel(
    int Id,
    string Provider,
    string? OrderId,
    string? PaymentId,
    decimal Amount,
    PaymentStatus Status,
    string? Method,
    DateTime CreatedAt,
    DateTime? CapturedAt,
    RefundStatus RefundStatus,
    decimal RefundAmount,
    string? RefundId,
    DateTime? RefundedAt,
    string? LastError,
    string? RefundError,
    int RefundAttempts);

public sealed class TicketViewModel
{
    public required string Reference { get; init; }
    public required BookingStatus Status { get; init; }
    public required int ShowId { get; init; }
    public required int MovieId { get; init; }
    public required string MovieTitle { get; init; }
    public required string Certificate { get; init; }
    public required string Language { get; init; }
    public required int DurationMinutes { get; init; }
    public string? PosterPath { get; init; }
    public string? BackdropPath { get; init; }
    public required string TheatreName { get; init; }
    public required string TheatreAddress { get; init; }
    public required string ScreenName { get; init; }
    public required DateTime StartTime { get; init; }
    public required bool ShowCancelled { get; init; }
    public IReadOnlyList<string> SeatLabels { get; init; } = [];
    public IReadOnlyList<PriceLineViewModel> PriceLines { get; init; } = [];
    public required decimal SubTotal { get; init; }
    public required decimal DiscountAmount { get; init; }
    public required decimal ConvenienceFee { get; init; }
    public required decimal TotalAmount { get; init; }
    public string? CouponCode { get; init; }
    public required string CustomerName { get; init; }
    public required string CustomerEmail { get; init; }
    public required DateTime CreatedAt { get; init; }
    public DateTime? ConfirmedAt { get; init; }
    public DateTime? CancelledAt { get; init; }
    public string? CancellationReason { get; init; }
    public DateTime? CheckedInAt { get; init; }
    public string? QrCodeDataUri { get; init; }
    public bool CanCancel { get; init; }
    public decimal CancellationRefund { get; init; }
    public int CancellationCutoffHours { get; init; }
    public IReadOnlyList<PaymentLineViewModel> Payments { get; init; } = [];
}

public sealed record MyBookingItemViewModel(
    string Reference,
    BookingStatus Status,
    int MovieId,
    string MovieTitle,
    string? PosterPath,
    string TheatreName,
    string ScreenName,
    DateTime StartTime,
    string Seats,
    int SeatCount,
    decimal TotalAmount,
    DateTime ExpiresAt,
    bool ShowCancelled,
    decimal RefundedAmount);

public sealed class MyBookingsViewModel
{
    public IReadOnlyList<MyBookingItemViewModel> AwaitingPayment { get; init; } = [];
    public IReadOnlyList<MyBookingItemViewModel> Upcoming { get; init; } = [];
    public IReadOnlyList<MyBookingItemViewModel> Past { get; init; } = [];
    public IReadOnlyList<MyBookingItemViewModel> CancelledOrExpired { get; init; } = [];
}
