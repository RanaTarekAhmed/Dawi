using System.ComponentModel.DataAnnotations;
using Dawi.Models;

namespace Dawi.ViewModels
{
    public class ProductViewModel
    {
        [Required(ErrorMessage = "اسم المنتج مطلوب.")]
        [StringLength(200)]
        public string ProductName { get; set; } = string.Empty;

        [Required(ErrorMessage = "الفئة الرئيسية (بشري / بيطري) مطلوبة.")]
        public string TargetAudience { get; set; } = MedicalCategories.Audiences.Human;

        [Required(ErrorMessage = "التصنيف مطلوب.")]
        public string Category { get; set; } = string.Empty;

        public string? SubCategory { get; set; }

        [Range(1, 10000, ErrorMessage = "الكمية يجب أن تكون بين 1 و 10000.")]
        public int Quantity { get; set; } = 1;

        [Required(ErrorMessage = "تاريخ الصلاحية مطلوب.")]
        public DateTime ExpiryDate { get; set; } = DateTime.Today.AddMonths(6);

        public int? PharmacyId { get; set; }

        public bool IsFreeDonation { get; set; } = true;

        [Range(0, 1000000, ErrorMessage = "السعر الأصلي يجب أن يكون 0 أو أكبر.")]
        public decimal OriginalPharmacyPrice { get; set; }

        [Range(0, 1000000, ErrorMessage = "سعر البائع يجب أن يكون 0 أو أكبر.")]
        public decimal SellerPrice { get; set; }

        [StringLength(100, ErrorMessage = "اسم المحافظة غير صالح.")]
        public string Governorate { get; set; } = string.Empty;

        [StringLength(300, ErrorMessage = "عنوان الاستلام يجب ألا يتجاوز 300 حرف.")]
        public string? SellerPickupAddress { get; set; }
    }
}
