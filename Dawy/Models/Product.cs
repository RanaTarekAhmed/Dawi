

namespace Dawi.Models
{

    public class Product
    {
        public int ProductId { get; set; }
        public int DonorId { get; set; }
        public User Donor { get; set; } = null!;

        public string ProductName { get; set; } = string.Empty;
        public string TargetAudience { get; set; } = MedicalCategories.Audiences.Human;
        public string Category { get; set; } = string.Empty;
        public string? SubCategory { get; set; }
        public string ListingFlow { get; set; } = ListingFlows.PharmacyMediated;

        public decimal OriginalPharmacyPrice { get; set; }
        public decimal SellerPrice { get; set; }
        public decimal PharmacyCommission { get; set; }
        public decimal SavingsAmount => Math.Max(0, OriginalPharmacyPrice - FinalBeneficiaryPrice);
        public int SavingsPercent => OriginalPharmacyPrice > 0
            ? (int)Math.Round(SavingsAmount * 100 / OriginalPharmacyPrice, MidpointRounding.AwayFromZero) : 0;
        public bool HasMarketDiscount => SavingsAmount > 0;
        public decimal ShippingFee { get; set; }
        public decimal PlatformFee { get; set; }
        public decimal PharmacyPurchaseCost { get; set; }
        public decimal FinalBeneficiaryPrice { get; set; }
        public string Governorate { get; set; } = string.Empty;
        public string? SellerPickupAddress { get; set; }

        public int Quantity { get; set; }
        public DateOnly ExpiryDate { get; set; }
        public string? ProductImageUrl { get; set; }
        public string Status { get; set; } = ProductStatus.Pending;
        public string? RejectionReason { get; set; }
        public int? PharmacyId { get; set; }
        public Pharmacy? Pharmacy { get; set; }

        public DateTime CreatedAt { get; set; }

        public ICollection<Request> Requests { get; set; } = new List<Request>();
    }
}


