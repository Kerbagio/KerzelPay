using KerzelPay.Services;
using Microsoft.AspNetCore.Mvc;
using Stripe;
using Stripe.Checkout;

namespace KerzelPay.Controllers.Api
{
    /// <summary>
    /// Stripe calls this address when a payment goes through, even if the customer closed the page before coming back.
    /// </summary>
    [Route("api/stripe/webhook")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public class StripeWebhookController : ControllerBase
    {
        private readonly TopUpService _topUpService;
        private readonly IConfiguration _configuration;

        public StripeWebhookController(TopUpService topUpService, IConfiguration configuration)
        {
            _topUpService = topUpService;
            _configuration = configuration;
        }

        [HttpPost]
        public async Task<IActionResult> Receive()
        {
            var secret = _configuration["Stripe:WebhookSecret"];
            if (string.IsNullOrEmpty(secret)) return NotFound();

            using var reader = new StreamReader(Request.Body);
            var json = await reader.ReadToEndAsync();

            Event stripeEvent;
            try
            {
                // Refuses a message that Stripe didn't sign
                stripeEvent = EventUtility.ConstructEvent(
                    json, Request.Headers["Stripe-Signature"], secret, throwOnApiVersionMismatch: false);
            }
            catch (StripeException)
            {
                return BadRequest();
            }

            if (stripeEvent.Type is EventTypes.CheckoutSessionCompleted or EventTypes.CheckoutSessionAsyncPaymentSucceeded
                && stripeEvent.Data.Object is Session session)
            {
                await _topUpService.CompleteAsync(session.Id);
            }

            return Ok();
        }
    }
}
