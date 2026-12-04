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
        decimal ShippingFee,
        decimal PlatformFee,
        decimal PharmacyPurchaseCost,
        decimal FinalBeneficiaryPrice,
        decimal SavingsAmount,
        int SavingsPercent,
        bool HasMarketDiscount);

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

    /// <summary>
    /// Enforces Dual-Flow pricing rules and flat governorate shipping:
    /// Flow A (PharmacyMediated): PharmacyPurchaseCost &lt;= 50% of OriginalPrice; paid resale = 100% OriginalPrice.
    /// Flow B (DirectC2C): SellerPrice &lt;= 50% of OriginalPrice + 5% PlatformFee; flat shipping added per delivery choice.
    /// </summary>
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

            // Free charity donation (SellerPrice == 0)
            if (sellerPrice == 0m)
            {
                return new PricingBreakdown(
                    IsValid: true,
                    ErrorMessage: null,
                    ListingFlow: normalizedFlow,
                    OriginalPrice: originalPrice,
                    SellerPrice: 0m,
                    ShippingFee: 0m,
                    PlatformFee: 0m,
                    PharmacyPurchaseCost: 0m,
                    FinalBeneficiaryPrice: 0m,
                    SavingsAmount: 0m,
                    SavingsPercent: 0,
                    HasMarketDiscount: false);
            }

            if (originalPrice <= 0m)
            {
                return Fail(normalizedFlow, originalPrice, sellerPrice,
                    "يجب إدخال السعر الرسمي/الأصلي بالصيدلية عند تحديد سعر للعرض.");
            }

            if (normalizedFlow == ListingFlows.PharmacyMediated)
            {
                var maxSellerAmount = Round2(originalPrice * (Options.MaxMedicineSellerPercent / 100m));
                if (sellerPrice > maxSellerAmount)
                {
                    return Fail(normalizedFlow, originalPrice, sellerPrice,
                        $"في مسار الأدوية عبر الصيدلية، الحد الأقصى لمستحق المتبرع/البائع هو {Options.MaxMedicineSellerPercent:0.#}% ({maxSellerAmount:0.00} ج.م).");
                }

                var shippingFee = Round2(originalPrice * (Options.MedicineShippingPercent / 100m));
                var platformFee = Round2(originalPrice * (Options.MedicinePlatformPercent / 100m));
                var pharmacyCost = Round2(sellerPrice + shippingFee + platformFee);
                var maxPharmacyCap = Round2(originalPrice * (Options.MaxMedicinePharmacyCapPercent / 100m));

                if (pharmacyCost > maxPharmacyCap)
                {
                    return Fail(normalizedFlow, originalPrice, sellerPrice,
                        $"تكلفة شراء الصيدلية ({pharmacyCost:0.00} ج.م) تتجاوز الحد الأقصى المسموح به ({Options.MaxMedicinePharmacyCapPercent:0.#}% = {maxPharmacyCap:0.00} ج.م).");
                }

                // Pharmacies dispense paid medicines at 100% official retail price (flat shipping added on home delivery).
                return new PricingBreakdown(
                    IsValid: true,
                    ErrorMessage: null,
                    ListingFlow: normalizedFlow,
                    OriginalPrice: originalPrice,
                    SellerPrice: sellerPrice,
                    ShippingFee: shippingFee,
                    PlatformFee: platformFee,
                    PharmacyPurchaseCost: pharmacyCost,
                    FinalBeneficiaryPrice: originalPrice,
                    SavingsAmount: 0m,
                    SavingsPercent: 0,
                    HasMarketDiscount: false);
            }
            else
            {
                var maxDeviceSeller = Round2(originalPrice * (Options.MaxDeviceSellerPercent / 100m));
                if (sellerPrice > maxDeviceSeller)
                {
                    return Fail(normalizedFlow, originalPrice, sellerPrice,
                        $"في مسار الأجهزة والمستلزمات المباشر (C2C)، الحد الأقصى لسعر البائع هو {Options.MaxDeviceSellerPercent:0.#}% ({maxDeviceSeller:0.00} ج.م).");
                }

                var platformFee = Round2(originalPrice * (Options.DevicePlatformPercent / 100m));
                var shippingFee = Round2(Options.SelfPickupShippingFee);
                var finalBeneficiaryPrice = Round2(sellerPrice + platformFee + shippingFee);

                if (finalBeneficiaryPrice >= originalPrice)
                {
                    return Fail(normalizedFlow, originalPrice, sellerPrice,
                        "السعر الأساسي للمستفيد في المسار المباشر يجب أن يكون أقل من السعر الأصلي بالسوق.");
                }

                var savingsAmount = Round2(originalPrice - finalBeneficiaryPrice);
                var savingsPercent = (int)Math.Round(savingsAmount / originalPrice * 100m, 0, MidpointRounding.AwayFromZero);

                return new PricingBreakdown(
                    IsValid: true,
                    ErrorMessage: null,
                    ListingFlow: normalizedFlow,
                    OriginalPrice: originalPrice,
                    SellerPrice: sellerPrice,
                    ShippingFee: shippingFee,
                    PlatformFee: platformFee,
                    PharmacyPurchaseCost: 0m,
                    FinalBeneficiaryPrice: finalBeneficiaryPrice,
                    SavingsAmount: savingsAmount,
                    SavingsPercent: savingsPercent,
                    HasMarketDiscount: savingsAmount > 0m);
            }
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
                ShippingFee: 0m,
                PlatformFee: 0m,
                PharmacyPurchaseCost: 0m,
                FinalBeneficiaryPrice: 0m,
                SavingsAmount: 0m,
                SavingsPercent: 0,
                HasMarketDiscount: false);
    }
}
