namespace Dawi.Models
{
    /// <summary>
    /// Centralized medical taxonomy covering Human and Veterinary audiences,
    /// subcategories, fulfillment flow mapping, and prescription requirements.
    /// </summary>
    public static class MedicalCategories
    {
        public static class Audiences
        {
            public const string Human = "Human";
            public const string Veterinary = "Veterinary";

            public static readonly string[] All = { Human, Veterinary };

            public static bool IsValid(string? audience) =>
                audience == Human || audience == Veterinary;

            public static string GetLabel(string? audience) => audience switch
            {
                Veterinary => "علاج بيطري ورعاية حيوانات",
                _ => "علاج بشري ومستلزمات طبية"
            };

            public static string GetShortLabel(string? audience) => audience switch
            {
                Veterinary => "بيطري",
                _ => "بشري"
            };
        }

        public sealed record CategoryDefinition(
            string Name,
            string Audience,
            string ListingFlow,
            bool RequiresPrescription,
            IReadOnlyList<string> SubCategories);

        public static readonly IReadOnlyList<CategoryDefinition> AllDefinitions = new List<CategoryDefinition>
        {
            // Human Categories
            new(
                Name: "أدوية حسب الأمراض",
                Audience: Audiences.Human,
                ListingFlow: ListingFlows.PharmacyMediated,
                RequiresPrescription: true,
                SubCategories: new[]
                {
                    "أمراض مزمنة (ضغط / سكر / قلب)",
                    "جهاز تنفسي وحساسية",
                    "جهاز هضمي ومعدة",
                    "مضادات حيوية وعدوى",
                    "جلدية",
                    "عيون وأذن"
                }),
            new(
                Name: "مسكنات وخافضات حرارة",
                Audience: Audiences.Human,
                ListingFlow: ListingFlows.PharmacyMediated,
                RequiresPrescription: true,
                SubCategories: Array.Empty<string>()),
            new(
                Name: "مهدئات وأعصاب",
                Audience: Audiences.Human,
                ListingFlow: ListingFlows.PharmacyMediated,
                RequiresPrescription: true,
                SubCategories: Array.Empty<string>()),
            new(
                Name: "فيتامينات ومكملات غذائية",
                Audience: Audiences.Human,
                ListingFlow: ListingFlows.PharmacyMediated,
                RequiresPrescription: false,
                SubCategories: Array.Empty<string>()),
            new(
                Name: "مستلزمات وأجهزة طبية",
                Audience: Audiences.Human,
                ListingFlow: ListingFlows.DirectC2C,
                RequiresPrescription: false,
                SubCategories: Array.Empty<string>()),

            // Veterinary Categories
            new(
                Name: "أدوية بيطرية وعلاج أمراض الحيوانات",
                Audience: Audiences.Veterinary,
                ListingFlow: ListingFlows.PharmacyMediated,
                RequiresPrescription: true,
                SubCategories: Array.Empty<string>()),
            new(
                Name: "مضادات حيوية ومسكنات بيطرية",
                Audience: Audiences.Veterinary,
                ListingFlow: ListingFlows.PharmacyMediated,
                RequiresPrescription: true,
                SubCategories: Array.Empty<string>()),
            new(
                Name: "فيتامينات ومكملات للحيوانات",
                Audience: Audiences.Veterinary,
                ListingFlow: ListingFlows.PharmacyMediated,
                RequiresPrescription: false,
                SubCategories: Array.Empty<string>()),
            new(
                Name: "مستلزمات وأجهزة بيطرية",
                Audience: Audiences.Veterinary,
                ListingFlow: ListingFlows.DirectC2C,
                RequiresPrescription: false,
                SubCategories: Array.Empty<string>())
        };

        public static IReadOnlyList<CategoryDefinition> GetByAudience(string? audience)
        {
            if (string.IsNullOrWhiteSpace(audience) || !Audiences.IsValid(audience))
                return AllDefinitions;

            return AllDefinitions.Where(c => c.Audience == audience).ToList();
        }

        public static IReadOnlyList<string> GetCategoryNames(string? audience) =>
            GetByAudience(audience).Select(c => c.Name).ToList();

        public static IReadOnlyList<string> GetSubCategories(string? audience, string? category)
        {
            if (string.IsNullOrWhiteSpace(category))
                return Array.Empty<string>();

            var match = AllDefinitions.FirstOrDefault(c =>
                c.Name == category &&
                (string.IsNullOrWhiteSpace(audience) || c.Audience == audience));

            return match?.SubCategories ?? Array.Empty<string>();
        }

        public static bool IsValidCategory(string? audience, string? category)
        {
            if (string.IsNullOrWhiteSpace(audience) || string.IsNullOrWhiteSpace(category))
                return false;

            return AllDefinitions.Any(c => c.Audience == audience && c.Name == category);
        }

        public static bool IsValidSubCategory(string? audience, string? category, string? subCategory)
        {
            var subs = GetSubCategories(audience, category);
            if (subs.Count == 0)
                return string.IsNullOrWhiteSpace(subCategory);

            return !string.IsNullOrWhiteSpace(subCategory) && subs.Contains(subCategory);
        }

        public static string GetListingFlow(string? category)
        {
            if (string.IsNullOrWhiteSpace(category))
                return ListingFlows.PharmacyMediated;

            var match = AllDefinitions.FirstOrDefault(c => c.Name == category);
            if (match != null)
                return match.ListingFlow;

            // Legacy category compatibility
            if (category == "أجهزة طبية" || category == "مستلزمات طبية")
                return ListingFlows.DirectC2C;

            return ListingFlows.PharmacyMediated;
        }

        public static bool IsDirectC2C(string? category) =>
            GetListingFlow(category) == ListingFlows.DirectC2C;

        public static bool RequiresPrescription(string? category)
        {
            if (string.IsNullOrWhiteSpace(category))
                return true;

            var match = AllDefinitions.FirstOrDefault(c => c.Name == category);
            if (match != null)
                return match.RequiresPrescription;

            // Legacy compatibility: "أدوية" required prescription; devices/supplies & vitamins did not
            return category == "أدوية";
        }
    }
}
