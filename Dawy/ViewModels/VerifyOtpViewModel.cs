using System.ComponentModel.DataAnnotations;

namespace Dawi.ViewModels
{
    public class VerifyOtpViewModel
    {
        public string Token { get; set; } = string.Empty;

        [Required(ErrorMessage = "أدخل كود التحقق.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "كود التحقق يجب أن يكون 6 أرقام.")]
        [Display(Name = "كود التحقق")]
        public string Code { get; set; } = string.Empty;

        public string? MaskedEmail { get; set; }

        public string? Error { get; set; }
    }
}
