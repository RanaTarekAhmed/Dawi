namespace Dawi.Models
{
    public static class PaymentStatuses
    {
        public const string Unpaid = "Unpaid";
        public const string PendingVerification = "PendingVerification";
        public const string CashOnPickup = "CashOnPickup";
        public const string Paid = "Paid";
    }

    public static class PaymentProviders
    {
        public const string Stripe = "Stripe";
        public const string VodafoneCash = "VodafoneCash";
        public const string InstaPay = "InstaPay";
        public const string CashOnPickup = "CashOnPickup";
        public const string Simulated = "Simulated";

        public static string GetLabel(string? provider) => provider switch
        {
            Stripe => "بطاقة بنكية (Stripe)",
            VodafoneCash => "فودافون كاش",
            InstaPay => "إنستا باي",
            CashOnPickup => "نقداً عند الاستلام",
            Simulated => "محاكاة محلية",
            _ => "غير محدد"
        };
    }
}
