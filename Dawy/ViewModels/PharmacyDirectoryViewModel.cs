using Dawi.Models;

namespace Dawi.ViewModels
{
    public class PharmacyDirectoryItemViewModel
    {
        public Pharmacy Pharmacy { get; set; } = null!;
        public double? DistanceKm { get; set; }
        public int AvailableProductsCount { get; set; }
    }

    public class PharmacyDirectoryViewModel
    {
        public List<PharmacyDirectoryItemViewModel> Items { get; set; } = new();
        public List<string> Cities { get; set; } = new();
        public string? City { get; set; }
        public string? Search { get; set; }
        public double UserLat { get; set; }
        public double UserLng { get; set; }
        public bool UsingDefaultLocation { get; set; }
        public double? MaxDistanceKm { get; set; }
        public bool VerifiedOnly { get; set; } = true;
        public string SortBy { get; set; } = "nearest";
    }
}
