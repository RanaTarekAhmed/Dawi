

using System.ComponentModel.DataAnnotations;

namespace Dawi.Models
{
    public class Request
    {
        public ICollection<AidRequest> AidRequests { get; set; } = new List<AidRequest>();
        public int RequestId { get; set; }

        public int BeneficiaryId { get; set; }
        public User Beneficiary { get; set; } = null!;

        public int ProductId { get; set; }
        public Product Product { get; set; } = null!;
        public string? PrescriptionImageUrl { get; set; }

        public string Status { get; set; } = RequestStatus.Pending;
        public DateTime RequestDate { get; set; }
        public int RequestedQuantity { get; set; }
        public DateTime? CollectionDate { get; set; }
        public decimal FeeAmount { get; set; }
        public decimal ShippingFee { get; set; }
        public bool IsPaid { get; set; }

        [MaxLength(30)]
        public string PaymentStatus { get; set; } = PaymentStatuses.Unpaid;

        [MaxLength(30)]
        public string? PaymentProvider { get; set; }

        public DateTime? PaidAt { get; set; }

        [MaxLength(200)]
        public string? StripeSessionId { get; set; }

        [MaxLength(200)]
        public string? StripePaymentIntentId { get; set; }

        [MaxLength(120)]
        public string? SenderPaymentAccount { get; set; }

        [MaxLength(100)]
        public string? TransferReference { get; set; }

        [MaxLength(300)]
        public string? TransferReceiptPath { get; set; }

        [MaxLength(300)]
        public string? PaymentRejectionReason { get; set; }

        public string DeliveryMethod { get; set; } = DeliveryMethods.PharmacyPickup;
        public string? Governorate { get; set; }
        public string? DeliveryAddress { get; set; }
        public string? RejectionReason { get; set; }

        public DateTime? CollectedAt { get; set; }   // وقت الاستلام الفعلي
    }
}


