using Stripe.Checkout;

namespace KerzelPay.Services
{
    public class StripeService
    {
        public async Task<Session> CreateCheckoutSessionAsync(
            decimal amount,
            string currencyCode,
            int accountId,
            string successUrl,
            string cancelUrl)
        {
            // Stripe expects the amount in the "smallest unit" (cents for USD/EUR/GBP)
            // LBP has no decimal subunit, so multiplier differs by currency.
            var stripeAmount = ToStripeAmount(amount, currencyCode);

            var options = new SessionCreateOptions
            {
                PaymentMethodTypes = new List<string> { "card" },
                LineItems = new List<SessionLineItemOptions>
                {
                    new SessionLineItemOptions
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            UnitAmount = stripeAmount,
                            Currency = currencyCode.ToLower(),
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = "Kerzel Pay account top-up",
                                Description = $"Top up your {currencyCode} account"
                            }
                        },
                        Quantity = 1
                    }
                },
                Mode = "payment",
                SuccessUrl = successUrl + "?session_id={CHECKOUT_SESSION_ID}",
                CancelUrl = cancelUrl,
                Metadata = new Dictionary<string, string>
                {
                    { "account_id", accountId.ToString() },
                    { "currency_code", currencyCode }
                }
            };

            var service = new SessionService();
            return await service.CreateAsync(options);
        }

        public async Task<Session> GetSessionAsync(string sessionId)
        {
            var service = new SessionService();
            return await service.GetAsync(sessionId);
        }

        /// <summary>The opposite of ToStripeAmount: 5000 cents is 50 dollars.</summary>
        public static decimal FromStripeAmount(long stripeAmount, string currencyCode)
        {
            return stripeAmount / (decimal)ToStripeAmount(1m, currencyCode);
        }

        private static long ToStripeAmount(decimal amount, string currencyCode)
        {
            // Zero-decimal currencies in Stripe (no cents)
            var zeroDecimal = new HashSet<string> { "LBP", "JPY", "KRW", "VND" };

            if (zeroDecimal.Contains(currencyCode.ToUpper()))
            {
                return (long)amount;
            }

            return (long)(amount * 100);  // cents
        }
    }
}