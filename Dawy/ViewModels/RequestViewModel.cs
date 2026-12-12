using System.ComponentModel.DataAnnotations;
using Dawi.Models;
using Microsoft.AspNetCore.Http;

namespace Dawi.ViewModels
{
    public class RequestViewModel
    {
        [Required]
        public int ProductId { get; set; }

        // للعرض فقط في الصفحة
        public string ProductName { get; set; } = string.Empty;
        public string TargetAudience { get; set; } = MedicalCategories.Audiences.Human;
        public string Category { get; set; } = string.Empty;
        public string? SubCategory { get; set; }
        public string ListingFlow { get; set; } = ListingFlows.PharmacyMediated;
        public bool RequiresPrescription { get; set; }
        public decimal OriginalPharmacyPrice { get; set; }
        public decimal SellerPrice { get; set; }
        public decimal PlatformFee { get; set; }
        public decimal FinalBeneficiaryPrice { get; set; }
        public bool HasPharmacy { get; set; }
        public string? PharmacyName { get; set; }
        public string OriginGovernorate { get; set; } = string.Empty;
        public string? PickupAddress { get; set; }
        public int AvailableQuantity { get; set; }

        [Range(1, 1000, ErrorMessage = "الكمية يجب أن تكون 1 على الأقل.")]
        public int Quantity { get; set; } = 1;

        [Required]
        public string DeliveryMethod { get; set; } = DeliveryMethods.PharmacyPickup;

        [StringLength(100, ErrorMessage = "اسم المحافظة غير صالح.")]
        public string? Governorate { get; set; }

        [StringLength(300, ErrorMessage = "عنوان التوصيل يجب ألا يتجاوز 300 حرف.")]
        public string? DeliveryAddress { get; set; }

        [Display(Name = "صورة الروشتة")]
        public IFormFile? PrescriptionImage { get; set; }

        [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
        public string? PrescriptionImageUrl { get; set; }
    }
}
