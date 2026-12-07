using BookMyMovie.Web.Options;
using Microsoft.Extensions.Options;

namespace BookMyMovie.Web.Services.Payments;

public sealed class RazorpayGateway(RazorpayClient client, IOptions<RazorpayOptions> options) : IPaymentGateway
{
    public string Name => PaymentOptions.Razorpay;

    public string? PublicKey => options.Value.KeyId;

    public bool IsConfigured => options.Value.IsConfigured;

    public async Task<GatewayOrder> CreateOrderAsync(
        long amount, string currency, string receipt, IReadOnlyDictionary<string, string> notes, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var order = await client.CreateOrderAsync(new RazorpayCreateOrderRequest(amount, currency, receipt, notes), cancellationToken);
        return new GatewayOrder(order.Id, order.Amount, order.Currency, order.Status);
    }

    public bool VerifySignature(string orderId, string paymentId, string signature) =>
        IsConfigured && PaymentSignature.Verify(orderId, paymentId, signature, options.Value.KeySecret);

    public async Task<GatewayPayment> FetchPaymentAsync(string paymentId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        return Map(await client.GetPaymentAsync(paymentId, cancellationToken));
    }

    public async Task<GatewayPayment> CaptureAsync(string paymentId, long amount, string currency, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        try
        {
            return Map(await client.CapturePaymentAsync(paymentId, amount, currency, cancellationToken));
        }
        catch (PaymentGatewayException ex) when (ex.Message.Contains("already been captured", StringComparison.OrdinalIgnoreCase))
        {
            return await FetchPaymentAsync(paymentId, cancellationToken);
        }
    }

    public async Task<IReadOnlyList<GatewayPayment>> FetchOrderPaymentsAsync(string orderId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var payments = await client.GetOrderPaymentsAsync(orderId, cancellationToken);
        return payments.Items.Select(Map).ToList();
    }

    public async Task<GatewayRefund> RefundAsync(string paymentId, long amount, string receipt, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var refund = await client.RefundAsync(paymentId, amount, receipt, cancellationToken);
        return new GatewayRefund(refund.Id, refund.Amount, refund.Status);
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new PaymentGatewayException("Razorpay keys are not configured (Razorpay:KeyId / Razorpay:KeySecret).");
        }
    }

    private static GatewayPayment Map(RazorpayPayment payment) => new(
        payment.Id,
        payment.OrderId,
        payment.Amount,
        payment.Currency,
        payment.Status,
        payment.Method,
        payment.ErrorDescription,
        payment.AmountRefunded);
}
