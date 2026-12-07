using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BookMyMovie.Web.Services.Payments;

/// <summary>
/// Minimal typed client for the Razorpay REST API (https://razorpay.com/docs/api/).
/// BaseAddress and Basic authentication are configured in Program.cs. No automatic retries:
/// callers decide what is safe to repeat.
/// </summary>
public sealed class RazorpayClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public Task<RazorpayOrder> CreateOrderAsync(RazorpayCreateOrderRequest request, CancellationToken cancellationToken) =>
        SendAsync<RazorpayOrder>(HttpMethod.Post, "orders", request, cancellationToken);

    public Task<RazorpayPayment> GetPaymentAsync(string paymentId, CancellationToken cancellationToken) =>
        SendAsync<RazorpayPayment>(HttpMethod.Get, $"payments/{Uri.EscapeDataString(paymentId)}", null, cancellationToken);

    public Task<RazorpayPayment> CapturePaymentAsync(string paymentId, long amount, string currency, CancellationToken cancellationToken) =>
        SendAsync<RazorpayPayment>(
            HttpMethod.Post, $"payments/{Uri.EscapeDataString(paymentId)}/capture", new { amount, currency }, cancellationToken);

    public Task<RazorpayCollection<RazorpayPayment>> GetOrderPaymentsAsync(string orderId, CancellationToken cancellationToken) =>
        SendAsync<RazorpayCollection<RazorpayPayment>>(
            HttpMethod.Get, $"orders/{Uri.EscapeDataString(orderId)}/payments", null, cancellationToken);

    public Task<RazorpayRefund> RefundAsync(string paymentId, long amount, string receipt, CancellationToken cancellationToken) =>
        SendAsync<RazorpayRefund>(
            HttpMethod.Post,
            $"payments/{Uri.EscapeDataString(paymentId)}/refund",
            new { amount, speed = "normal", receipt },
            cancellationToken);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new PaymentGatewayException("Could not reach Razorpay. Please check the internet connection.", ex);
        }

        using (response)
        {
            var payload = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new PaymentGatewayException(ReadErrorDescription(payload) ?? $"Razorpay returned HTTP {(int)response.StatusCode}.");
            }

            return JsonSerializer.Deserialize<T>(payload, JsonOptions)
                   ?? throw new PaymentGatewayException("Razorpay returned an empty response.");
        }
    }

    private static string? ReadErrorDescription(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<RazorpayErrorEnvelope>(payload, JsonOptions)?.Error?.Description;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed record RazorpayCreateOrderRequest(long Amount, string Currency, string Receipt, IReadOnlyDictionary<string, string> Notes);

public sealed record RazorpayOrder(string Id, long Amount, string Currency, string? Receipt, string Status);

public sealed record RazorpayPayment(
    string Id,
    string? OrderId,
    long Amount,
    string Currency,
    string Status,
    string? Method,
    long AmountRefunded,
    string? ErrorCode,
    string? ErrorDescription);

public sealed record RazorpayRefund(string Id, long Amount, string? PaymentId, string Status);

public sealed record RazorpayCollection<T>(int Count, IReadOnlyList<T> Items);

public sealed record RazorpayErrorEnvelope(RazorpayError? Error);

public sealed record RazorpayError(string? Code, string? Description);
