namespace Dawi.Models
{
    /// <summary>
    /// Official Egyptian governorates used for pharmacy locations, seller listings,
    /// and flat-rate delivery fee calculation.
    /// </summary>
    public static class EgyptianGovernorates
    {
        public static readonly IReadOnlyList<string> All = new[]
        {
            "القاهرة",
            "الجيزة",
            "القليوبية",
            "الإسكندرية",
            "الشرقية",
            "الدقهلية",
            "المنوفية",
            "الغربية",
            "البحيرة",
            "الإسماعيلية",
            "بورسعيد",
            "السويس",
            "دمياط",
            "كفر الشيخ",
            "مطروح",
            "الفيوم",
            "بني سويف",
            "المنيا",
            "أسيوط",
            "سوهاج",
            "قنا",
            "الأقصر",
            "أسوان",
            "البحر الأحمر",
            "الوادي الجديد",
            "شمال سيناء",
            "جنوب سيناء"
        };

        public static bool IsValid(string? governorate) =>
            !string.IsNullOrWhiteSpace(governorate) &&
            All.Any(g => string.Equals(g, governorate.Trim(), StringComparison.Ordinal));

        public static bool IsSameGovernorate(string? originGovernorate, string? destinationGovernorate)
        {
            if (string.IsNullOrWhiteSpace(originGovernorate) || string.IsNullOrWhiteSpace(destinationGovernorate))
                return false;

            return string.Equals(originGovernorate.Trim(), destinationGovernorate.Trim(), StringComparison.Ordinal);
        }
    }
}
