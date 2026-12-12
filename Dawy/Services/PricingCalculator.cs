using Dawi.Models;
using Microsoft.Extensions.Options;

namespace Dawi.Services
{
    public sealed record PricingBreakdown(
        bool IsValid,
        string? ErrorMessage,
        string ListingFlow,
        decimal OriginalPrice,
        decimal SellerPrice,
        decimal PharmacyCommission,
        decimal PlatformFee,
        decimal PharmacyPurchaseCost,
        decimal FinalBeneficiaryPrice,
        decimal SavingsAmount,
        int SavingsPercent,
        bool HasMarketDiscount)
    {
        public void ApplyTo(Product product)
        {
            product.OriginalPharmacyPrice = OriginalPrice;
            product.SellerPrice = SellerPrice;
            product.ShippingFee = 0;
            product.PharmacyCommission = PharmacyCommission;
            product.PlatformFee = PlatformFee;
            product.PharmacyPurchaseCost = PharmacyPurchaseCost;
            product.FinalBeneficiaryPrice = FinalBeneficiaryPrice;
        }
    }

    public sealed record DeliveryPricingResult(
        string DeliveryMethod,
        string? OriginGovernorate,
        string? DestinationGovernorate,
        bool IsSameGovernorate,
        decimal UnitPrice,
        int Quantity,
        decimal ItemsSubtotal,
        decimal ShippingFee,
        decimal TotalFee);

    public interface IPricingCalculator
    {
        PricingOptions Options { get; }
        PricingBreakdown Calculate(string listingFlow, decimal originalPrice, decimal sellerPrice);
        decimal CalculateShippingFee(string? deliveryMethod, string? originGovernorate, string? destinationGovernorate);
        DeliveryPricingResult CalculateOrderTotal(Product product, int quantity, string? deliveryMethod, string? destinationGovernorate);
    }

    public sealed class PricingCalculator : IPricingCalculator
    {
        public PricingOptions Options { get; }

        public PricingCalculator(IOptions<PricingOptions> options)
        {
            Options = options.Value ?? new PricingOptions();
        }

        public PricingBreakdown Calculate(string listingFlow, decimal originalPrice, decimal sellerPrice)
        {
            var normalizedFlow = ListingFlows.IsValid(listingFlow)
                ? listingFlow
                : ListingFlows.PharmacyMediated;

            if (originalPrice < 0m)
                return Fail(normalizedFlow, originalPrice, sellerPrice, "السعر الأصلي لا يمكن أن يكون قيمة سالبة.");

            if (sellerPrice < 0m)
                return Fail(normalizedFlow, originalPrice, sellerPrice, "سعر البائع/المتبرع لا يمكن أن يكون قيمة سالبة.");

            originalPrice = Round2(originalPrice);
            sellerPrice = Round2(sellerPrice);

            var viaPharmacy = normalizedFlow == ListingFlows.PharmacyMediated;
            var sellerCap = viaPharmacy ? Options.MaxMedicineSellerPercent : Options.MaxDeviceSellerPercent;
            if (sellerPrice > originalPrice * sellerCap / 100m)
                return Fail(normalizedFlow, originalPrice, sellerPrice,
                    $"يجب ألا يتجاوز سعر البائع {sellerCap:0.#}% من السعر الأصلي.");

            var platformRate = viaPharmacy ? Options.MedicinePlatformPercent : Options.DevicePlatformPercent;
            var platform = sellerPrice == 0 ? 0 : Round2(originalPrice * platformRate / 100m);
            var pharmacy = sellerPrice == 0 || !viaPharmacy ? 0 : Round2(originalPrice * Options.PharmacyCommissionPercent / 100m);
            var total = sellerPrice + pharmacy + platform;
            if (sellerPrice > 0 && (total >= originalPrice ||
                (viaPharmacy && total > originalPrice * Options.MaxMedicineBeneficiaryPercent / 100m)))
                return Fail(normalizedFlow, originalPrice, sellerPrice, "اخفض سعر البائع ليظل سعر المستفيد ضمن الحد المسموح بعد التقريب.");

            var savings = originalPrice - total;
            var percent = originalPrice > 0 ? (int)Math.Round(savings * 100 / originalPrice, MidpointRounding.AwayFromZero) : 0;
            return new PricingBreakdown(true, null, normalizedFlow, originalPrice, sellerPrice, pharmacy,
                platform, viaPharmacy ? total : 0, total, savings, percent, savings > 0);
        }

        public decimal CalculateShippingFee(string? deliveryMethod, string? originGovernorate, string? destinationGovernorate)
        {
            if (DeliveryMethods.IsPickup(deliveryMethod))
                return Round2(Options.SelfPickupShippingFee);

            return EgyptianGovernorates.IsSameGovernorate(originGovernorate, destinationGovernorate)
                ? Round2(Options.SameGovernorateShippingFee)
                : Round2(Options.DifferentGovernorateShippingFee);
        }

        public DeliveryPricingResult CalculateOrderTotal(
            Product product,
            int quantity,
            string? deliveryMethod,
            string? destinationGovernorate)
        {
            var normalizedQty = Math.Max(1, quantity);
            var normalizedMethod = DeliveryMethods.IsValid(deliveryMethod)
                ? deliveryMethod!
                : DeliveryMethods.HomeDelivery;

            var originGov = !string.IsNullOrWhiteSpace(product.Pharmacy?.Governorate)
                ? product.Pharmacy!.Governorate
                : product.Governorate;

            var isPickup = DeliveryMethods.IsPickup(normalizedMethod);
            var sameGov = !isPickup && EgyptianGovernorates.IsSameGovernorate(originGov, destinationGovernorate);
            var shippingFee = CalculateShippingFee(normalizedMethod, originGov, destinationGovernorate);
            var unitPrice = Round2(product.FinalBeneficiaryPrice);
            var itemsSubtotal = Round2(unitPrice * normalizedQty);
            var totalFee = Round2(itemsSubtotal + shippingFee);

            return new DeliveryPricingResult(
                DeliveryMethod: normalizedMethod,
                OriginGovernorate: string.IsNullOrWhiteSpace(originGov) ? null : originGov.Trim(),
                DestinationGovernorate: isPickup || string.IsNullOrWhiteSpace(destinationGovernorate)
                    ? null
                    : destinationGovernorate.Trim(),
                IsSameGovernorate: sameGov,
                UnitPrice: unitPrice,
                Quantity: normalizedQty,
                ItemsSubtotal: itemsSubtotal,
                ShippingFee: shippingFee,
                TotalFee: totalFee);
        }

        private static decimal Round2(decimal value) =>
            Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static PricingBreakdown Fail(string flow, decimal originalPrice, decimal sellerPrice, string error) =>
            new(
                IsValid: false,
                ErrorMessage: error,
                ListingFlow: flow,
                OriginalPrice: originalPrice,
                SellerPrice: sellerPrice,
                PharmacyCommission: 0m,
                PlatformFee: 0m,
                PharmacyPurchaseCost: 0m,
                FinalBeneficiaryPrice: 0m,
                SavingsAmount: 0m,
                SavingsPercent: 0,
                HasMarketDiscount: false);
    }
}
