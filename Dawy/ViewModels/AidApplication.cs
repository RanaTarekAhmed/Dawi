using System.ComponentModel.DataAnnotations;
using Dawi.Models;

namespace Dawi.ViewModels;

public class AidApplication
{
    [Required(ErrorMessage = "أدخل الاسم الكامل."), StringLength(160)]
    public string FullName { get; set; } = "";
    [Required(ErrorMessage = "أدخل البريد الإلكتروني."), EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";
    [Required(ErrorMessage = "أدخل رقم الهاتف."), Phone, StringLength(30)]
    public string PhoneNumber { get; set; } = "";
    [Required(ErrorMessage = "اختر المحافظة."), StringLength(100)]
    public string Governorate { get; set; } = "";
    [Required(ErrorMessage = "أدخل عنوان المنزل بالتفصيل."), StringLength(500)]
    public string Address { get; set; } = "";
    [StringLength(200)] public string? RequestedProductName { get; set; }
    public int? RequestId { get; set; }
    [Required(ErrorMessage = "وضّح سبب احتياجك للدعم."), StringLength(3000)]
    public string FinancialNotes { get; set; } = "";
    [Required(ErrorMessage = "أرفق الروشتة الطبية.")] public IFormFile? Prescription { get; set; }
    public IReadOnlyList<Request> Orders { get; set; } = [];
}
