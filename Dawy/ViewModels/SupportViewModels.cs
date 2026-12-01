using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Dawi.ViewModels
{
    public class ComplaintViewModel
    {
        [Required(ErrorMessage = "يرجى كتابة الاسم.")]
        [StringLength(150, ErrorMessage = "الاسم طويل جداً.")]
        [Display(Name = "الاسم")]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "يرجى كتابة البريد الإلكتروني.")]
        [EmailAddress(ErrorMessage = "صيغة البريد الإلكتروني غير صحيحة.")]
        [StringLength(200)]
        [Display(Name = "البريد الإلكتروني")]
        public string Email { get; set; } = string.Empty;

        [Phone(ErrorMessage = "رقم الهاتف غير صحيح.")]
        [StringLength(20)]
        [Display(Name = "رقم الهاتف (اختياري)")]
        public string? PhoneNumber { get; set; }

        [Required(ErrorMessage = "يرجى اختيار نوع الشكوى.")]
        [Display(Name = "نوع الشكوى")]
        public string Type { get; set; } = string.Empty;

        [Required(ErrorMessage = "يرجى كتابة تفاصيل الشكوى.")]
        [StringLength(4000, MinimumLength = 10, ErrorMessage = "اكتب تفاصيل الشكوى (10 أحرف على الأقل).")]
        [Display(Name = "تفاصيل الشكوى")]
        public string Details { get; set; } = string.Empty;

        [Display(Name = "مرفق (اختياري)")]
        public IFormFile? Attachment { get; set; }
    }

    public class SuggestionViewModel
    {
        [Required(ErrorMessage = "يرجى كتابة الاسم.")]
        [StringLength(150, ErrorMessage = "الاسم طويل جداً.")]
        [Display(Name = "الاسم")]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "يرجى كتابة البريد الإلكتروني.")]
        [EmailAddress(ErrorMessage = "صيغة البريد الإلكتروني غير صحيحة.")]
        [StringLength(200)]
        [Display(Name = "البريد الإلكتروني")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "يرجى اختيار نوع المقترح.")]
        [Display(Name = "نوع المقترح")]
        public string Type { get; set; } = string.Empty;

        [Required(ErrorMessage = "يرجى كتابة المقترح.")]
        [StringLength(4000, MinimumLength = 10, ErrorMessage = "اكتب المقترح (10 أحرف على الأقل).")]
        [Display(Name = "المقترح")]
        public string Details { get; set; } = string.Empty;
    }

    public class ComplaintTrackingViewModel
    {
        public string? Reference { get; set; }
        public string? Email { get; set; }
        public string? Error { get; set; }
        public Dawi.Models.Complaint? Complaint { get; set; }
        public bool Searched { get; set; }

        /// <summary>هل المستخدم مسجل الدخول؟</summary>
        public bool IsSignedIn { get; set; }

        /// <summary>شكاوى الحساب الحالي مرتبة من الأحدث، لملء الرقم تلقائيًا وعرض القائمة المنسدلة.</summary>
        public List<Dawi.Models.Complaint> MyComplaints { get; set; } = new();
    }
}
