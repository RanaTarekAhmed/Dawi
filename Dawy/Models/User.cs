
using System.ComponentModel.DataAnnotations;
namespace Dawi.Models
{
    public class User
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        [EmailAddress]
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string Role { get; set; } = string.Empty;


        [RegularExpression(@"^\d{14}$", ErrorMessage = "الرقم القومي لازم يكون 14 رقم")]
        public string NationalId { get; set; } = string.Empty;  
        public DateTime CreatedAt { get; set; }
        public bool IsActive { get; set; } = true;

        /// <summary>هل تم تأكيد البريد الإلكتروني عبر كود OTP؟</summary>
        public bool EmailConfirmed { get; set; }

        /// <summary>رمز عشوائي يستخدم في رابط صفحة تأكيد البريد.</summary>
        [StringLength(64)]
        public string? EmailVerificationToken { get; set; }

        /// <summary>معرّف حساب Google المرتبط بهذا المستخدم (claim sub).</summary>
        [StringLength(200)]
        public string? GoogleId { get; set; }

        // Navigation
        public ICollection<Product> DonatedProducts { get; set; } = new List<Product>();
        public ICollection<Request> Requests { get; set; } = new List<Request>();
        public ICollection<Pharmacy> ManagedPharmacies { get; set; } = new List<Pharmacy>();
        public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
        public ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
        public ICollection<Complaint> Complaints { get; set; } = new List<Complaint>();
        public ICollection<Suggestion> Suggestions { get; set; } = new List<Suggestion>();
        public ICollection<OtpCode> OtpCodes { get; set; } = new List<OtpCode>();
    }
}


