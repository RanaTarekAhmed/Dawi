namespace Dawi.Models
{
    public static class ComplaintStatus
    {
        public const string Pending = "Pending";      // قيد الانتظار
        public const string InReview = "InReview";    // قيد المراجعة
        public const string Resolved = "Resolved";    // تم الحل
        public const string Rejected = "Rejected";    // مرفوضة

        public static readonly string[] All = { Pending, InReview, Resolved, Rejected };

        public static bool IsValid(string? status) =>
            !string.IsNullOrWhiteSpace(status) && All.Contains(status);

        public static string Label(string? status) => status switch
        {
            Resolved => "تم الحل",
            Rejected => "مرفوضة",
            InReview => "قيد المراجعة",
            _ => "قيد الانتظار"
        };

        public static string BadgeClass(string? status) => status switch
        {
            Resolved => "badge-approved",
            Rejected => "badge-rejected",
            InReview => "badge-info-soft",
            _ => "badge-pending"
        };
    }

    public static class ComplaintTypes
    {
        public const string LateCollection = "تأخير استلام";
        public const string ProductDefect = "عيوب في المنتج";
        public const string PricingIssue = "مشكلة في الأسعار";
        public const string Other = "شكوى أخرى";

        public static readonly string[] All = { LateCollection, ProductDefect, PricingIssue, Other };

        public static bool IsValid(string? type) =>
            !string.IsNullOrWhiteSpace(type) && All.Contains(type.Trim());
    }

    public static class SuggestionTypes
    {
        public const string NewIdea = "فكرة جديدة";
        public const string PlatformImprovement = "تطوير المنصة";
        public const string Experience = "تحسين تجربة الاستخدام";
        public const string Other = "مقترح آخر";

        public static readonly string[] All = { NewIdea, PlatformImprovement, Experience, Other };

        public static bool IsValid(string? type) =>
            !string.IsNullOrWhiteSpace(type) && All.Contains(type.Trim());
    }
}
