using System.Security.Cryptography;
using System.Text;

namespace BookMyMovie.Web.Services.Payments;

/// <summary>The subset of a Razorpay-style gateway the booking flow needs. Amounts are in paise.</summary>
public interface IPaymentGateway
{
    /// <summary>Stored on each payment row so a payment is always handled by the gateway that created it.</summary>
    string Name { get; }

    /// <summary>Public key handed to the browser checkout.</summary>
    string? PublicKey { get; }

    bool IsConfigured { get; }

    Task<GatewayOrder> CreateOrderAsync(
        long amount, string currency, string receipt, IReadOnlyDictionary<string, string> notes, CancellationToken cancellationToken);

    bool VerifySignature(string orderId, string paymentId, string signature);

    Task<GatewayPayment> FetchPaymentAsync(string paymentId, CancellationToken cancellationToken);

    /// <summary>Captures an authorized payment; returns the current payment if it was already captured.</summary>
    Task<GatewayPayment> CaptureAsync(string paymentId, long amount, string currency, CancellationToken cancellationToken);

    Task<IReadOnlyList<GatewayPayment>> FetchOrderPaymentsAsync(string orderId, CancellationToken cancellationToken);

    Task<GatewayRefund> RefundAsync(string paymentId, long amount, string receipt, CancellationToken cancellationToken);
}

public sealed record GatewayOrder(string Id, long Amount, string Currency, string Status);

/// <summary>Status is Razorpay's: created, authorized, captured, refunded or failed.</summary>
public sealed record GatewayPayment(
    string Id,
    string? OrderId,
    long Amount,
    string Currency,
    string Status,
    string? Method,
    string? ErrorDescription,
    long AmountRefunded);

/// <summary>Status is Razorpay's: pending, processed or failed.</summary>
public sealed record GatewayRefund(string Id, long Amount, string Status);

public sealed class PaymentGatewayException(string message, Exception? innerException = null) : Exception(message, innerException);

public static class PaymentSignature
{
    /// <summary>Razorpay checkout signature: hex HMAC-SHA256 of "order_id|payment_id" keyed with the key secret.</summary>
    public static string Compute(string orderId, string paymentId, string secret) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{orderId}|{paymentId}")));

    public static bool Verify(string orderId, string paymentId, string signature, string secret)
    {
        var expected = Encoding.ASCII.GetBytes(Compute(orderId, paymentId, secret));
        var actual = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
