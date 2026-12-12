namespace Dawi.Models
{
    /// <summary>
    /// Configurable pricing caps and fee rates bound to the "Pricing" section in appsettings.json.
    /// </summary>
    public class PricingOptions
    {
        public const string SectionName = "Pricing";

        // Flow A: Medicines (Pharmacy-Mediated, strict 50% pharmacy purchase cap)
        public decimal MaxMedicineBeneficiaryPercent { get; set; } = 50m;
        public decimal MaxMedicineSellerPercent { get; set; } = 40m;
        public decimal DefaultMedicineSellerPercent { get; set; } = 30m;
        public decimal PharmacyCommissionPercent { get; set; } = 5m;
        public decimal MedicinePlatformPercent { get; set; } = 5m;

        // Flow B: Medical Devices & Supplies (Direct C2C allowed)
        public decimal MaxDeviceSellerPercent { get; set; } = 50m;
        public decimal DefaultDeviceSellerPercent { get; set; } = 50m;
        public decimal DevicePlatformPercent { get; set; } = 5m;

        // Flat Shipping Rates by Delivery Choice & Governorate (EGP)
        public decimal SelfPickupShippingFee { get; set; } = 0m;
        public decimal SameGovernorateShippingFee { get; set; } = 40m;
        public decimal DifferentGovernorateShippingFee { get; set; } = 80m;
    }
}
