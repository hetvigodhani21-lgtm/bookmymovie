namespace BookMyMovie.Web.Models;

public enum SeatCategory
{
    Regular,
    Premium,
    Recliner,
}

public enum BookingStatus
{
    PendingPayment,
    Confirmed,
    Cancelled,
    Expired,
}

public enum ReservationStatus
{
    Held,
    Booked,
}

public enum PaymentStatus
{
    Created,
    Captured,
    Abandoned,
}

public enum RefundStatus
{
    None,
    Pending,
    Processed,
    Failed,
}

public enum DiscountType
{
    Percentage,
    Flat,
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";
}
