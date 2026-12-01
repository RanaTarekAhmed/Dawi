namespace Dawi.Models
{
    /// <summary>
    /// كود تحقق مؤقت (OTP) يُخزَّن مُهشّرًا ولا يُرسل إلا مرة واحدة عند إنشائه.
    /// </summary>
    public class OtpCode
    {
        public int OtpCodeId { get; set; }
        public int UserId { get; set; }
        public string Purpose { get; set; } = OtpPurposes.EmailConfirm;
        public string Destination { get; set; } = string.Empty;
        public string CodeHash { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public int Attempts { get; set; }
        public DateTime? ConsumedAt { get; set; }

        public User? User { get; set; }
    }

    public static class OtpPurposes
    {
        public const string EmailConfirm = "EmailConfirm";
    }
}
