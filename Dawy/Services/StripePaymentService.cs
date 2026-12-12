using Dawi.Models;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace Dawi.Services
{
    public sealed class StripePaymentService : IPaymentService
    {
        private readonly StripeOptions _options;

        public StripePaymentService(IOptions<StripeOptions> options)
        {
            _options = options.Value;
        }

        public bool IsStripeConfigured => _options.IsConfigured;
        public bool IsStripeTestMode => _options.IsTestMode;

        public async Task<(string SessionId, string CheckoutUrl)> CreateStripeCheckoutSessionAsync(
            Request request,
            int beneficiaryId,
            string successUrl,
            string cancelUrl,
            CancellationToken ct = default)
        {
            if (!_options.IsConfigured)
                throw new InvalidOperationException("Stripe secret key is not configured.");

            var unitAmount = (long)Math.Round(request.FeeAmount * 100m, MidpointRounding.AwayFromZero);
            var productName = request.Product?.ProductName ?? $"طلب رقم #{request.RequestId}";

            var options = new SessionCreateOptions
            {
                AllowedPaymentMethodTypes = new List<string> { "card" },
                Mode = "payment",
                SuccessUrl = successUrl,
                CancelUrl = cancelUrl,
                ClientReferenceId = request.RequestId.ToString(),
                Metadata = new Dictionary<string, string>
                {
                    ["requestId"] = request.RequestId.ToString(),
                    ["beneficiaryId"] = beneficiaryId.ToString()
                },
                LineItems = new List<SessionLineItemOptions>
                {
                    new()
                    {
                        Quantity = 1,
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = string.IsNullOrWhiteSpace(_options.Currency)
                                ? "egp"
                                : _options.Currency.Trim().ToLowerInvariant(),
                            UnitAmount = unitAmount,
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = productName,
                                Description = $"طلب داوي #{request.RequestId} — الكمية: {request.RequestedQuantity}"
                            }
                        }
                    }
                }
            };

            var client = new StripeClient(_options.SecretKey);
            var service = new SessionService(client);
            var session = await service.CreateAsync(options, cancellationToken: ct);

            return (session.Id, session.Url);
        }

        public async Task<(bool IsPaid, string? PaymentIntentId, int? RequestId)> VerifyStripeSessionAsync(
            string sessionId,
            CancellationToken ct = default)
        {
            if (!_options.IsConfigured || string.IsNullOrWhiteSpace(sessionId))
                return (false, null, null);

            var client = new StripeClient(_options.SecretKey);
            var service = new SessionService(client);
            var session = await service.GetAsync(sessionId, cancellationToken: ct);

            string? rawRequestId = null;
            session.Metadata?.TryGetValue("requestId", out rawRequestId);
            rawRequestId ??= session.ClientReferenceId;

            int? parsedRequestId = int.TryParse(rawRequestId, out var id) ? id : null;
            var isPaid = string.Equals(session.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase);

            return (isPaid, session.PaymentIntentId, parsedRequestId);
        }

        public Event ConstructWebhookEvent(string jsonPayload, string stripeSignatureHeader)
        {
            if (string.IsNullOrWhiteSpace(_options.WebhookSecret))
                throw new InvalidOperationException("Stripe webhook secret is not configured.");

            return EventUtility.ConstructEvent(
                jsonPayload,
                stripeSignatureHeader,
                _options.WebhookSecret,
                tolerance: 300,
                throwOnApiVersionMismatch: false);
        }
    }
}
