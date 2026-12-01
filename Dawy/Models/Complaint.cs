namespace Dawi.Models
{
    public class Complaint
    {
        public int ComplaintId { get; set; }

        // رقم مرجعي يظهر للمستخدم للمتابعة، ورمز وصول يمنع فتح الشكوى من غير صاحبها.
        public string ReferenceNumber { get; set; } = string.Empty;
        public string AccessToken { get; set; } = string.Empty;

        public int? UserId { get; set; }
        public User? User { get; set; }

        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public string? AttachmentUrl { get; set; }

        public string Status { get; set; } = ComplaintStatus.Pending;
        public string? AdminReply { get; set; }
        public DateTime? RepliedAt { get; set; }
        public DateTime? ReplyEmailSentAt { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
