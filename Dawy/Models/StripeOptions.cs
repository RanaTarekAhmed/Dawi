namespace Dawi.Models
{
    public class StripeOptions
    {
        public const string SectionName = "Stripe";

        public string PublishableKey { get; set; } = string.Empty;
        public string SecretKey { get; set; } = string.Empty;
        public string WebhookSecret { get; set; } = string.Empty;
        public string Currency { get; set; } = "egp";

        public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretKey);
        public bool IsTestMode => SecretKey.StartsWith("sk_test_", StringComparison.OrdinalIgnoreCase);
    }
}
