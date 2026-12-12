using Microsoft.EntityFrameworkCore;
using Dawi.Models;

namespace Dawi.Data
{
    public class DawiContext : DbContext
    {
        public DawiContext(DbContextOptions<DawiContext> options)
            : base(options)
        {
        }

        public DbSet<AidRequest> AidRequests => Set<AidRequest>();
        public DbSet<User> Users { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<Request> Requests { get; set; }
        public DbSet<Pharmacy> Pharmacies { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<Complaint> Complaints { get; set; }
        public DbSet<Suggestion> Suggestions { get; set; }
        public DbSet<OtpCode> OtpCodes { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ---------- User ----------
            modelBuilder.Entity<AidRequest>(entity =>
            {
                entity.HasIndex(a => a.ReferenceNumber).IsUnique();
                entity.HasIndex(a => a.RequestId).IsUnique().HasFilter("[RequestId] IS NOT NULL AND [Status] = 'Approved'");
                entity.Property(a => a.SubsidyAmount).HasPrecision(18, 2);
                entity.HasOne(a => a.Request).WithMany(r => r.AidRequests).HasForeignKey(a => a.RequestId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Product>().WithMany().HasForeignKey(a => a.ProductId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<User>().WithMany().HasForeignKey(a => a.ReviewedByAdminId).OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<User>(entity =>
            {
                entity.HasKey(u => u.UserId);

                entity.Property(u => u.FullName).IsRequired().HasMaxLength(150);
                entity.Property(u => u.Email).IsRequired().HasMaxLength(200);
                entity.Property(u => u.PasswordHash).IsRequired().HasMaxLength(500);
                entity.Property(u => u.PhoneNumber).HasMaxLength(20);
                entity.Property(u => u.Role).IsRequired().HasMaxLength(30);
                entity.Property(u => u.NationalId).IsRequired().HasMaxLength(14);
                entity.Property(u => u.IsActive).IsRequired();
                entity.Property(u => u.CreatedAt).HasDefaultValueSql("GETUTCDATE()");

                entity.Property(u => u.EmailConfirmed).HasDefaultValue(false);
                entity.Property(u => u.EmailVerificationToken).HasMaxLength(64);
                entity.Property(u => u.GoogleId).HasMaxLength(200);

                entity.HasIndex(u => u.Email).IsUnique();
                entity.HasIndex(u => u.NationalId).IsUnique();
                entity.HasIndex(u => u.EmailVerificationToken);
                entity.HasIndex(u => u.GoogleId).IsUnique().HasFilter("[GoogleId] IS NOT NULL");
            });

            modelBuilder.Entity<OtpCode>(entity =>
            {
                entity.HasKey(o => o.OtpCodeId);

                entity.Property(o => o.Purpose).IsRequired().HasMaxLength(50);
                entity.Property(o => o.Destination).IsRequired().HasMaxLength(200);
                entity.Property(o => o.CodeHash).IsRequired().HasMaxLength(128);
                entity.Property(o => o.CreatedAt).HasDefaultValueSql("GETUTCDATE()");

                entity.HasOne(o => o.User)
                    .WithMany(u => u.OtpCodes)
                    .HasForeignKey(o => o.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(o => new { o.UserId, o.Purpose, o.ConsumedAt });
                entity.HasIndex(o => o.ExpiresAt);
            });

            modelBuilder.Entity<Notification>(entity =>
            {
                entity.HasKey(n => n.NotificationId);
                entity.Property(n => n.Title).IsRequired().HasMaxLength(150);
                entity.Property(n => n.Message).IsRequired().HasMaxLength(1000);
                entity.Property(n => n.Link).HasMaxLength(500);
                entity.Property(n => n.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
                entity.HasOne(n => n.User).WithMany(u => u.Notifications)
                    .HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });
            });

            modelBuilder.Entity<AuditLog>(entity =>
            {
                entity.HasKey(a => a.AuditLogId);
                entity.Property(a => a.Action).IsRequired().HasMaxLength(100);
                entity.Property(a => a.EntityName).IsRequired().HasMaxLength(100);
                entity.Property(a => a.EntityId).HasMaxLength(100);
                entity.Property(a => a.Details).HasMaxLength(2000);
                entity.HasOne(a => a.User).WithMany(u => u.AuditLogs)
                    .HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(a => a.CreatedAt);
            });

            // ---------- Support: Complaints ----------
            modelBuilder.Entity<Complaint>(entity =>
            {
                entity.HasKey(c => c.ComplaintId);

                entity.Property(c => c.ReferenceNumber).IsRequired().HasMaxLength(40);
                entity.Property(c => c.AccessToken).IsRequired().HasMaxLength(64);
                entity.Property(c => c.Name).IsRequired().HasMaxLength(150);
                entity.Property(c => c.Email).IsRequired().HasMaxLength(200);
                entity.Property(c => c.PhoneNumber).HasMaxLength(20);
                entity.Property(c => c.Type).IsRequired().HasMaxLength(100);
                entity.Property(c => c.Details).IsRequired().HasMaxLength(4000);
                entity.Property(c => c.AttachmentUrl).HasMaxLength(500);
                entity.Property(c => c.Status).IsRequired().HasMaxLength(30);
                entity.Property(c => c.AdminReply).HasMaxLength(4000);
                entity.Property(c => c.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
                entity.Property(c => c.UpdatedAt).HasDefaultValueSql("GETUTCDATE()");

                entity.HasIndex(c => c.ReferenceNumber).IsUnique();
                entity.HasIndex(c => new { c.Status, c.CreatedAt });
                entity.HasIndex(c => c.Email);

                entity.HasOne(c => c.User).WithMany(u => u.Complaints)
                    .HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.SetNull);
            });

            // ---------- Support: Suggestions ----------
            modelBuilder.Entity<Suggestion>(entity =>
            {
                entity.HasKey(s => s.SuggestionId);

                entity.Property(s => s.AccessToken).IsRequired().HasMaxLength(64);
                entity.Property(s => s.Name).IsRequired().HasMaxLength(150);
                entity.Property(s => s.Email).IsRequired().HasMaxLength(200);
                entity.Property(s => s.Type).IsRequired().HasMaxLength(100);
                entity.Property(s => s.Details).IsRequired().HasMaxLength(4000);
                entity.Property(s => s.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
                entity.HasIndex(s => s.CreatedAt);
                entity.HasIndex(s => s.Email);

                entity.HasOne(s => s.User).WithMany(u => u.Suggestions)
                    .HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.SetNull);
            });

            // ---------- Pharmacy ----------
            modelBuilder.Entity<Pharmacy>(entity =>
            {
                entity.HasKey(p => p.PharmacyId);

                entity.Property(p => p.PharmacyName).IsRequired().HasMaxLength(150);
                entity.Property(p => p.Address).IsRequired().HasMaxLength(300);
                entity.Property(p => p.Governorate).IsRequired().HasMaxLength(100).HasDefaultValue(string.Empty);
                entity.Property(p => p.PhoneNumber).IsRequired().HasMaxLength(20);
                entity.Property(p => p.RegistrationStatus).IsRequired().HasMaxLength(30)
                    .HasDefaultValue(PharmacyRegistrationStatus.Pending);
                entity.Property(p => p.RegistrationRejectionReason).HasMaxLength(500);
                entity.Property(p => p.LicenseDocumentUrl).HasMaxLength(500);
                entity.Property(p => p.IdentityDocumentUrl).HasMaxLength(500);

                // الصيدلي (User) -> صيدلياته
                entity.HasOne(p => p.Pharmacist)
                      .WithMany(u => u.ManagedPharmacies)
                      .HasForeignKey(p => p.PharmacistId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // ---------- Product ----------
            modelBuilder.Entity<Product>(entity =>
            {
                entity.HasKey(p => p.ProductId);

                entity.Property(p => p.ProductName).IsRequired().HasMaxLength(200);
                entity.Property(p => p.TargetAudience).IsRequired().HasMaxLength(30)
                    .HasDefaultValue(MedicalCategories.Audiences.Human);
                entity.Property(p => p.Category).IsRequired().HasMaxLength(100);
                entity.Property(p => p.SubCategory).HasMaxLength(100);
                entity.Property(p => p.ListingFlow).IsRequired().HasMaxLength(30)
                    .HasDefaultValue(ListingFlows.PharmacyMediated);
                entity.Property(p => p.OriginalPharmacyPrice).HasPrecision(18, 2);
                entity.Property(p => p.SellerPrice).HasPrecision(18, 2);
                entity.Property(p => p.ShippingFee).HasPrecision(18, 2);
                entity.Property(p => p.PharmacyCommission).HasPrecision(18, 2);
                entity.Property(p => p.PlatformFee).HasPrecision(18, 2);
                entity.Property(p => p.PharmacyPurchaseCost).HasPrecision(18, 2);
                entity.Property(p => p.FinalBeneficiaryPrice).HasPrecision(18, 2);
                entity.Property(p => p.Governorate).IsRequired().HasMaxLength(100).HasDefaultValue(string.Empty);
                entity.Property(p => p.SellerPickupAddress).HasMaxLength(300);
                entity.Property(p => p.Status).IsRequired().HasMaxLength(30);
                entity.Property(p => p.ProductImageUrl).HasMaxLength(500);
                entity.Property(p => p.RejectionReason).HasMaxLength(500);
                entity.HasIndex(p => p.Status);
                entity.HasIndex(p => new { p.TargetAudience, p.Category });
                entity.HasIndex(p => p.ListingFlow);
                entity.Property(p => p.CreatedAt).HasDefaultValueSql("GETUTCDATE()");


                // المتبرع -> المنتجات اللي تبرع بيها
                entity.HasOne(p => p.Donor)
                      .WithMany(u => u.DonatedProducts)
                      .HasForeignKey(p => p.DonorId)
                      .OnDelete(DeleteBehavior.Restrict);

                // الصيدلية (اختياري)
                entity.HasOne(p => p.Pharmacy)
                      .WithMany()
                      .HasForeignKey(p => p.PharmacyId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // ---------- Request ----------
            modelBuilder.Entity<Request>(entity =>
            {
                entity.HasKey(r => r.RequestId);

                entity.Property(r => r.PrescriptionImageUrl).HasMaxLength(500);
                entity.Property(r => r.Status).IsRequired().HasMaxLength(30);
                entity.Property(r => r.RejectionReason).HasMaxLength(500);
                entity.Property(r => r.FeeAmount).HasPrecision(18, 2);
                entity.Property(r => r.ShippingFee).HasPrecision(18, 2).HasDefaultValue(0m);
                entity.Property(r => r.PaymentStatus).IsRequired().HasMaxLength(30)
                    .HasDefaultValue(PaymentStatuses.Unpaid);
                entity.Property(r => r.PaymentProvider).HasMaxLength(30);
                entity.Property(r => r.StripeSessionId).HasMaxLength(200);
                entity.Property(r => r.StripePaymentIntentId).HasMaxLength(200);
                entity.Property(r => r.SenderPaymentAccount).HasMaxLength(120);
                entity.Property(r => r.TransferReference).HasMaxLength(100);
                entity.Property(r => r.TransferReceiptPath).HasMaxLength(300);
                entity.Property(r => r.PaymentRejectionReason).HasMaxLength(300);
                entity.Property(r => r.DeliveryMethod).IsRequired().HasMaxLength(30)
                    .HasDefaultValue(DeliveryMethods.PharmacyPickup);
                entity.Property(r => r.Governorate).HasMaxLength(100);
                entity.Property(r => r.DeliveryAddress).HasMaxLength(300);
                entity.Property(r => r.RequestDate).HasDefaultValueSql("GETUTCDATE()");
                entity.ToTable(t => t.HasCheckConstraint("CK_Request_RequestedQuantity", "[RequestedQuantity] > 0"));
                entity.HasIndex(r => new { r.BeneficiaryId, r.Status });
                entity.HasIndex(r => r.PaymentStatus);

                // المستفيد -> طلباته
                entity.HasOne(r => r.Beneficiary)
                      .WithMany(u => u.Requests)
                      .HasForeignKey(r => r.BeneficiaryId)
                      .OnDelete(DeleteBehavior.Restrict);


                // المنتج -> طلباته
                entity.HasOne(r => r.Product)
                      .WithMany(p => p.Requests)
                      .HasForeignKey(r => r.ProductId)
                      .OnDelete(DeleteBehavior.Cascade);
            });
        }
    }
}


