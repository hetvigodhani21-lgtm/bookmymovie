using System.Collections.Concurrent;
using System.Security.Cryptography;
using BookMyMovie.Web.Options;

namespace BookMyMovie.Web.Services.Payments;

/// <summary>
/// In-memory stand-in for Razorpay, registered only in Development when Payments:Provider is "Fake".
/// It lets the whole booking flow be exercised (and scripted) without a browser or gateway keys.
/// State is lost on restart.
/// </summary>
public sealed class FakePaymentGateway : IPaymentGateway
{
    private const string Secret = "fake-gateway-secret";

    private readonly ConcurrentDictionary<string, GatewayOrder> _orders = new();
    private readonly ConcurrentDictionary<string, GatewayPayment> _payments = new();

    public string Name => PaymentOptions.Fake;

    public string? PublicKey => "rzp_test_fake";

    public bool IsConfigured => true;

    public Task<GatewayOrder> CreateOrderAsync(
        long amount, string currency, string receipt, IReadOnlyDictionary<string, string> notes, CancellationToken cancellationToken)
    {
        var order = new GatewayOrder("order_FAKE" + RandomNumberGenerator.GetHexString(12), amount, currency, "created");
        _orders[order.Id] = order;
        return Task.FromResult(order);
    }

    /// <summary>Simulates the customer paying (or failing to pay) in the checkout window.</summary>
    public (string PaymentId, string Signature) SimulatePayment(string orderId, bool succeed)
    {
        if (!_orders.TryGetValue(orderId, out var order))
        {
            throw new PaymentGatewayException("Unknown order (the fake gateway forgets orders when the app restarts).");
        }

        var payment = new GatewayPayment(
            "pay_FAKE" + RandomNumberGenerator.GetHexString(12),
            orderId,
            order.Amount,
            order.Currency,
            succeed ? "captured" : "failed",
            "card",
            succeed ? null : "Your card was declined (simulated).",
            0);
        _payments[payment.Id] = payment;
        return (payment.Id, PaymentSignature.Compute(orderId, payment.Id, Secret));
    }

    public bool VerifySignature(string orderId, string paymentId, string signature) =>
        PaymentSignature.Verify(orderId, paymentId, signature, Secret);

    public Task<GatewayPayment> FetchPaymentAsync(string paymentId, CancellationToken cancellationToken) =>
        _payments.TryGetValue(paymentId, out var payment)
            ? Task.FromResult(payment)
            : throw new PaymentGatewayException("The id provided does not exist.");

    public Task<GatewayPayment> CaptureAsync(string paymentId, long amount, string currency, CancellationToken cancellationToken)
    {
        var payment = _payments.AddOrUpdate(
            paymentId,
            _ => throw new PaymentGatewayException("The id provided does not exist."),
            (_, existing) => existing.Status == "authorized" ? existing with { Status = "captured" } : existing);
        return Task.FromResult(payment);
    }

    public Task<IReadOnlyList<GatewayPayment>> FetchOrderPaymentsAsync(string orderId, CancellationToken cancellationToken)
    {
        IReadOnlyList<GatewayPayment> payments = _payments.Values.Where(p => p.OrderId == orderId).ToList();
        return Task.FromResult(payments);
    }

    public Task<GatewayRefund> RefundAsync(string paymentId, long amount, string receipt, CancellationToken cancellationToken)
    {
        if (!_payments.TryGetValue(paymentId, out var payment) || payment.Status != "captured")
        {
            throw new PaymentGatewayException("Only captured payments can be refunded.");
        }

        if (payment.AmountRefunded + amount > payment.Amount)
        {
            throw new PaymentGatewayException("The refund amount exceeds the amount paid.");
        }

        _payments[paymentId] = payment with { AmountRefunded = payment.AmountRefunded + amount };
        return Task.FromResult(new GatewayRefund("rfnd_FAKE" + RandomNumberGenerator.GetHexString(12), amount, "processed"));
    }
}
