namespace Dawi.Models
{
    /// <summary>
    /// Supported listing fulfillment flows and beneficiary delivery methods.
    /// </summary>
    public static class ListingFlows
    {
        /// <summary>Flow A: Mandatory verified pharmacy intermediary (all medicines &amp; supplements).</summary>
        public const string PharmacyMediated = "PharmacyMediated";

        /// <summary>Flow B: Direct peer-to-peer (C2C) allowed (medical devices &amp; supplies).</summary>
        public const string DirectC2C = "DirectC2C";

        public static bool IsValid(string? flow) =>
            flow == PharmacyMediated || flow == DirectC2C;

        public static string GetLabel(string? flow) => flow switch
        {
            DirectC2C => "توصيل مباشر من البائع (C2C)",
            _ => "عبر صيدلية معتمدة"
        };
    }

    public static class DeliveryMethods
    {
        public const string PharmacyPickup = "PharmacyPickup";
        public const string SelfPickup = "SelfPickup";
        public const string HomeDelivery = "HomeDelivery";

        public static bool IsValid(string? method) =>
            method == PharmacyPickup || method == SelfPickup || method == HomeDelivery;

        public static bool IsPickup(string? method) =>
            method == PharmacyPickup || method == SelfPickup;

        public static string GetLabel(string? method) => method switch
        {
            HomeDelivery => "توصيل للمنزل",
            SelfPickup => "استلام شخصي (0 ج.م شحن)",
            _ => "استلام من الصيدلية (0 ج.م شحن)"
        };
    }
}
