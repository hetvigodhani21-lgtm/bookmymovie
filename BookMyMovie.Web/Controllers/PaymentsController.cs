using BookMyMovie.Web.Data;
using BookMyMovie.Web.Services;
using BookMyMovie.Web.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookMyMovie.Web.Controllers;

/// <summary>AJAX endpoints called by checkout.js after the payment window closes.</summary>
[Authorize]
[Route("payments")]
public class PaymentsController(AppDbContext db, PaymentProcessor processor, IPaymentGateway gateway) : Controller
{
    public sealed record VerifyPaymentRequest(string? OrderId, string? PaymentId, string? Signature);

    /// <param name="SkipCallback">Simulates the customer closing the browser right after paying: the gateway has the
    /// payment but our callback never runs, so only the reconciliation job can confirm it.</param>
    public sealed record FakePaymentRequest(string? OrderId, bool Succeed, bool SkipCallback = false);

    public sealed record PaymentFailureRequest(string? OrderId, string? Description);

    [HttpPost("verify")]
    public async Task<IActionResult> Verify([FromBody] VerifyPaymentRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.PaymentId) || string.IsNullOrWhiteSpace(request.Signature))
        {
            return BadRequest(new { success = false, message = "Incomplete payment details." });
        }

        var paymentId = await FindPaymentIdAsync(request.OrderId, cancellationToken);
        if (paymentId is null)
        {
            return NotFound(new { success = false, message = "Payment not found." });
        }

        var result = await processor.ProcessAsync(paymentId.Value, request.PaymentId, request.Signature, cancellationToken);
        return ToResponse(result);
    }

    /// <summary>Development-only stand-in for the Razorpay window (see FakePaymentGateway).</summary>
    [HttpPost("fake")]
    public async Task<IActionResult> Fake([FromBody] FakePaymentRequest request, CancellationToken cancellationToken)
    {
        if (gateway is not FakePaymentGateway fake)
        {
            return NotFound();
        }

        var paymentId = await FindPaymentIdAsync(request.OrderId, cancellationToken);
        if (paymentId is null)
        {
            return NotFound(new { success = false, message = "Payment not found." });
        }

        var (gatewayPaymentId, signature) = fake.SimulatePayment(request.OrderId!, request.Succeed);
        if (!request.Succeed)
        {
            await processor.RecordErrorAsync(paymentId.Value, "Your card was declined (simulated).", cancellationToken);
            return Ok(new { success = false, outcome = "Failed", message = "Payment failed: your card was declined (simulated). You can try again." });
        }

        if (request.SkipCallback)
        {
            return Ok(new { success = false, outcome = "Pending", message = "Payment captured at the gateway; callback skipped (simulated closed browser)." });
        }

        return ToResponse(await processor.ProcessAsync(paymentId.Value, gatewayPaymentId, signature, cancellationToken));
    }

    /// <summary>Records why a payment attempt failed (Razorpay's payment.failed event), for support and the admin view.</summary>
    [HttpPost("failed")]
    public async Task<IActionResult> Failed([FromBody] PaymentFailureRequest request, CancellationToken cancellationToken)
    {
        var paymentId = await FindPaymentIdAsync(request.OrderId, cancellationToken);
        if (paymentId is not null && !string.IsNullOrWhiteSpace(request.Description))
        {
            await processor.RecordErrorAsync(paymentId.Value, request.Description, cancellationToken);
        }

        return NoContent();
    }

    private async Task<int?> FindPaymentIdAsync(string? orderId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(orderId))
        {
            return null;
        }

        var userId = User.GetRequiredUserId();
        return await db.Payments.AsNoTracking()
            .Where(p => p.RazorpayOrderId == orderId && p.Booking.UserId == userId)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private IActionResult ToResponse(PaymentResult result)
    {
        var body = new
        {
            success = result.Succeeded,
            outcome = result.Outcome.ToString(),
            message = result.Message,
            redirectUrl = result.BookingReference is null
                ? null
                : Url.Action("Ticket", "Bookings", new { reference = result.BookingReference }),
        };
        return result.Outcome == PaymentOutcome.Invalid ? BadRequest(body) : Ok(body);
    }
}
