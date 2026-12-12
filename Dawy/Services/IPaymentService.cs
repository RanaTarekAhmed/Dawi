using Dawi.Models;

namespace Dawi.Services
{
    public interface IPaymentService
    {
        bool IsStripeConfigured { get; }
        bool IsStripeTestMode { get; }

        Task<(string SessionId, string CheckoutUrl)> CreateStripeCheckoutSessionAsync(
            Request request,
            int beneficiaryId,
            string successUrl,
            string cancelUrl,
            CancellationToken ct = default);

        Task<(bool IsPaid, string? PaymentIntentId, int? RequestId)> VerifyStripeSessionAsync(
            string sessionId,
            CancellationToken ct = default);

        Stripe.Event ConstructWebhookEvent(string jsonPayload, string stripeSignatureHeader);
    }
}
