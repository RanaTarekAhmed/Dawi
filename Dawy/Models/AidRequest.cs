using System.ComponentModel.DataAnnotations;

namespace Dawi.Models;

public static class AidStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

public static class AidSupportTypes
{
    public const string FullFree = "FullFree";
    public const string PartialDiscount = "PartialDiscount";
}

public class AidRequest
{
    public int AidRequestId { get; set; }
    [MaxLength(17)] public string ReferenceNumber { get; set; } = "";
    public int? UserId { get; set; }
    [MaxLength(160)] public string FullName { get; set; } = "";
    [MaxLength(254)] public string Email { get; set; } = "";
    [MaxLength(30)] public string PhoneNumber { get; set; } = "";
    [MaxLength(100)] public string Governorate { get; set; } = "";
    [MaxLength(500)] public string Address { get; set; } = "";
    [MaxLength(200)] public string RequestedProductName { get; set; } = "";
    public int? ProductId { get; set; }
    public int? RequestId { get; set; }
    public Request? Request { get; set; }
    [MaxLength(300)] public string PrescriptionUrl { get; set; } = "";
    [MaxLength(3000)] public string FinancialNotes { get; set; } = "";
    [MaxLength(20)] public string Status { get; set; } = AidStatuses.Pending;
    [MaxLength(20)] public string? SupportType { get; set; }
    [Range(0, 100)] public int DiscountPercent { get; set; }
    public decimal SubsidyAmount { get; set; }
    [MaxLength(2000)] public string? AdminNote { get; set; }
    public int? ReviewedByAdminId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}
