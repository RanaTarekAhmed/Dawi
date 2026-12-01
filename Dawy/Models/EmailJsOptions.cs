namespace Dawi.Models
{
    /// <summary>
    /// إعدادات EmailJS العامة (المفتاح العام ورقم الخدمة آمنان للعرض في المتصفح).
    /// تُقرأ من appsettings.json ويمكن تركها فارغة إلى أن يتم إنشاء الحساب.
    /// </summary>
    public class EmailJsOptions
    {
        public string PublicKey { get; set; } = string.Empty;
        public string ServiceId { get; set; } = string.Empty;
        public string TemplateId { get; set; } = string.Empty;
        public string ComplaintTemplateId { get; set; } = string.Empty;
        public string SuggestionTemplateId { get; set; } = string.Empty;
        public string ReplyTemplateId { get; set; } = string.Empty;
        public string AdminEmail { get; set; } = "dawiadmin@gmail.com";

        public bool IsConfigured => !string.IsNullOrWhiteSpace(PublicKey)
                                    && !string.IsNullOrWhiteSpace(ServiceId);

        public string ResolveComplaintTemplateId() =>
            string.IsNullOrWhiteSpace(ComplaintTemplateId) ? TemplateId : ComplaintTemplateId;

        public string ResolveSuggestionTemplateId() =>
            string.IsNullOrWhiteSpace(SuggestionTemplateId) ? TemplateId : SuggestionTemplateId;

        public string ResolveReplyTemplateId() =>
            string.IsNullOrWhiteSpace(ReplyTemplateId) ? TemplateId : ReplyTemplateId;
    }
}
