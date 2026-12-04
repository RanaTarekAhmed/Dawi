using Dawi.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Data
{
    public static class DbInitializer
    {
        public static void Initialize(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<DawiContext>();
            var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

            context.Database.Migrate();

            if (!context.Users.Any(u => u.Email == "admin@dawi.com"))
            {
                context.Users.Add(CreateUser(passwordHasher, "مدير داوي", "admin@dawi.com", "01000000000", "00000000000000", Roles.Admin, "Admin@123"));
            }

            if (!context.Users.Any(u => u.Email == "donor.demo@dawi.com"))
            {
                context.Users.Add(CreateUser(passwordHasher, "متبرع تجريبي", "donor.demo@dawi.com", "01000000001", "11111111111111", Roles.Donor, "Demo@123"));
            }

            var pharmacist = context.Users.FirstOrDefault(u => u.Email == "pharmacist.demo@dawi.com");
            if (pharmacist == null)
            {
                pharmacist = CreateUser(passwordHasher, "صيدلي تجريبي", "pharmacist.demo@dawi.com", "01000000002", "22222222222222", Roles.Pharmacist, "Demo@123");
                context.Users.Add(pharmacist);
            }

            if (!context.Users.Any(u => u.Email == "beneficiary.demo@dawi.com"))
            {
                context.Users.Add(CreateUser(passwordHasher, "مستفيد تجريبي", "beneficiary.demo@dawi.com", "01000000003", "33333333333333", Roles.Beneficiary, "Demo@123"));
            }

            context.SaveChanges();

            var pharmacySeeds = new[]
            {
                new
                {
                    Name = "صيدلية داوي التجريبية",
                    Address = "شارع النيل، وسط البلد",
                    Governorate = "القاهرة",
                    City = "القاهرة",
                    Phone = "01000000002",
                    Lat = 30.0444,
                    Lng = 31.2357
                },
                new
                {
                    Name = "صيدلية الشفاء — مدينة نصر",
                    Address = "42 شارع عباس العقاد، مدينة نصر",
                    Governorate = "القاهرة",
                    City = "القاهرة",
                    Phone = "01012345601",
                    Lat = 30.0561,
                    Lng = 31.3396
                },
                new
                {
                    Name = "صيدلية النور — المعادي",
                    Address = "18 شارع 9، المعادي",
                    Governorate = "القاهرة",
                    City = "القاهرة",
                    Phone = "01012345602",
                    Lat = 29.9602,
                    Lng = 31.2569
                },
                new
                {
                    Name = "صيدلية الحياة — مصر الجديدة",
                    Address = "7 ميدان روكسي، مصر الجديدة",
                    Governorate = "القاهرة",
                    City = "القاهرة",
                    Phone = "01012345603",
                    Lat = 30.0910,
                    Lng = 31.3189
                }
            };

            Pharmacy? mainPharmacy = null;
            var seededPharmacies = new List<Pharmacy>();

            foreach (var seed in pharmacySeeds)
            {
                var existing = context.Pharmacies.FirstOrDefault(p => p.PharmacyName == seed.Name);
                if (existing == null)
                {
                    existing = new Pharmacy
                    {
                        PharmacyName = seed.Name,
                        Address = seed.Address,
                        Governorate = seed.Governorate,
                        City = seed.City,
                        PhoneNumber = seed.Phone,
                        Latitude = seed.Lat,
                        Longitude = seed.Lng,
                        PharmacistId = pharmacist.UserId,
                        IsVerified = true,
                        RegistrationStatus = PharmacyRegistrationStatus.Approved,
                        ReviewedAt = DateTime.UtcNow
                    };
                    context.Pharmacies.Add(existing);
                }
                else
                {
                    if (!existing.Latitude.HasValue || !existing.Longitude.HasValue)
                    {
                        existing.Latitude = seed.Lat;
                        existing.Longitude = seed.Lng;
                    }
                    if (string.IsNullOrWhiteSpace(existing.Governorate))
                    {
                        existing.Governorate = seed.Governorate;
                    }
                }

                seededPharmacies.Add(existing);
                mainPharmacy ??= existing;
            }

            context.SaveChanges();

            var donor = context.Users.First(u => u.Email == "donor.demo@dawi.com");
            var nasrCityPharmacy = seededPharmacies.ElementAtOrDefault(1) ?? mainPharmacy!;
            var maadiPharmacy = seededPharmacies.ElementAtOrDefault(2) ?? mainPharmacy!;
            var heliopolisPharmacy = seededPharmacies.ElementAtOrDefault(3) ?? mainPharmacy!;

            if (!context.Products.Any())
            {
                context.Products.AddRange(
                    new Product
                    {
                        DonorId = donor.UserId,
                        ProductName = "باراسيتامول 500 مجم",
                        TargetAudience = MedicalCategories.Audiences.Human,
                        Category = "مسكنات وخافضات حرارة",
                        ListingFlow = ListingFlows.PharmacyMediated,
                        OriginalPharmacyPrice = 35m,
                        SellerPrice = 0m,
                        ShippingFee = 0m,
                        PlatformFee = 0m,
                        PharmacyPurchaseCost = 0m,
                        FinalBeneficiaryPrice = 0m,
                        Governorate = "القاهرة",
                        Quantity = 20,
                        ExpiryDate = DateOnly.FromDateTime(DateTime.Today.AddYears(1)),
                        Status = ProductStatus.Approved,
                        PharmacyId = mainPharmacy!.PharmacyId,
                        CreatedAt = DateTime.UtcNow
                    },
                    new Product
                    {
                        DonorId = donor.UserId,
                        ProductName = "كونكور 5 مجم (علاج الضغط)",
                        TargetAudience = MedicalCategories.Audiences.Human,
                        Category = "أدوية حسب الأمراض",
                        SubCategory = "أمراض مزمنة (ضغط / سكر / قلب)",
                        ListingFlow = ListingFlows.PharmacyMediated,
                        OriginalPharmacyPrice = 100m,
                        SellerPrice = 30m,
                        ShippingFee = 5m,
                        PlatformFee = 5m,
                        PharmacyPurchaseCost = 40m,
                        FinalBeneficiaryPrice = 100m,
                        Governorate = "القاهرة",
                        SellerPickupAddress = "شارع التسعين، التجمع الخامس، القاهرة",
                        Quantity = 10,
                        ExpiryDate = DateOnly.FromDateTime(DateTime.Today.AddMonths(10)),
                        Status = ProductStatus.Approved,
                        PharmacyId = nasrCityPharmacy.PharmacyId,
                        CreatedAt = DateTime.UtcNow
                    },
                    new Product
                    {
                        DonorId = donor.UserId,
                        ProductName = "فيتامين د3 1000 وحدة",
                        TargetAudience = MedicalCategories.Audiences.Human,
                        Category = "فيتامينات ومكملات غذائية",
                        ListingFlow = ListingFlows.PharmacyMediated,
                        OriginalPharmacyPrice = 90m,
                        SellerPrice = 0m,
                        ShippingFee = 0m,
                        PlatformFee = 0m,
                        PharmacyPurchaseCost = 0m,
                        FinalBeneficiaryPrice = 0m,
                        Governorate = "القاهرة",
                        Quantity = 12,
                        ExpiryDate = DateOnly.FromDateTime(DateTime.Today.AddMonths(14)),
                        Status = ProductStatus.Approved,
                        PharmacyId = maadiPharmacy.PharmacyId,
                        CreatedAt = DateTime.UtcNow
                    },
                    new Product
                    {
                        DonorId = donor.UserId,
                        ProductName = "جهاز قياس ضغط ديجيتال أومرون",
                        TargetAudience = MedicalCategories.Audiences.Human,
                        Category = "مستلزمات وأجهزة طبية",
                        ListingFlow = ListingFlows.DirectC2C,
                        OriginalPharmacyPrice = 500m,
                        SellerPrice = 250m,
                        ShippingFee = 0m,
                        PlatformFee = 25m,
                        PharmacyPurchaseCost = 0m,
                        FinalBeneficiaryPrice = 275m,
                        Governorate = "القاهرة",
                        SellerPickupAddress = "ميدان الإسماعيلية، مصر الجديدة، القاهرة",
                        Quantity = 3,
                        ExpiryDate = DateOnly.FromDateTime(DateTime.Today.AddYears(2)),
                        Status = ProductStatus.Approved,
                        PharmacyId = null,
                        CreatedAt = DateTime.UtcNow
                    });
            }

            if (!context.Products.Any(p => p.TargetAudience == MedicalCategories.Audiences.Veterinary))
            {
                context.Products.AddRange(
                    new Product
                    {
                        DonorId = donor.UserId,
                        ProductName = "أموكسيسيلين بيطري واسع المجال",
                        TargetAudience = MedicalCategories.Audiences.Veterinary,
                        Category = "مضادات حيوية ومسكنات بيطرية",
                        ListingFlow = ListingFlows.PharmacyMediated,
                        OriginalPharmacyPrice = 100m,
                        SellerPrice = 30m,
                        ShippingFee = 5m,
                        PlatformFee = 5m,
                        PharmacyPurchaseCost = 40m,
                        FinalBeneficiaryPrice = 100m,
                        Governorate = "القاهرة",
                        SellerPickupAddress = "شارع مصطفى النحاس، مدينة نصر، القاهرة",
                        Quantity = 8,
                        ExpiryDate = DateOnly.FromDateTime(DateTime.Today.AddMonths(9)),
                        Status = ProductStatus.Approved,
                        PharmacyId = heliopolisPharmacy.PharmacyId,
                        CreatedAt = DateTime.UtcNow
                    },
                    new Product
                    {
                        DonorId = donor.UserId,
                        ProductName = "جهاز قياس حرارة بيطري رقمي",
                        TargetAudience = MedicalCategories.Audiences.Veterinary,
                        Category = "مستلزمات وأجهزة بيطرية",
                        ListingFlow = ListingFlows.DirectC2C,
                        OriginalPharmacyPrice = 200m,
                        SellerPrice = 100m,
                        ShippingFee = 0m,
                        PlatformFee = 10m,
                        PharmacyPurchaseCost = 0m,
                        FinalBeneficiaryPrice = 110m,
                        Governorate = "الجيزة",
                        SellerPickupAddress = "شارع جامعة الدول، المهندسين، الجيزة",
                        Quantity = 4,
                        ExpiryDate = DateOnly.FromDateTime(DateTime.Today.AddYears(2)),
                        Status = ProductStatus.Approved,
                        PharmacyId = null,
                        CreatedAt = DateTime.UtcNow
                    });
            }

            context.SaveChanges();

            // Idempotent backfill for databases migrated from earlier versions
            var pharmaciesNeedingGov = context.Pharmacies
                .Where(p => p.Governorate == string.Empty)
                .ToList();
            foreach (var ph in pharmaciesNeedingGov)
            {
                ph.Governorate = EgyptianGovernorates.IsValid(ph.City) ? ph.City.Trim() : "القاهرة";
            }

            var productsNeedingMigration = context.Products
                .Include(p => p.Pharmacy)
                .Where(p => p.Governorate == string.Empty
                         || (p.ListingFlow == ListingFlows.DirectC2C && p.ShippingFee > 0m))
                .ToList();
            foreach (var prod in productsNeedingMigration)
            {
                if (string.IsNullOrWhiteSpace(prod.Governorate))
                {
                    prod.Governorate = prod.Pharmacy != null && !string.IsNullOrWhiteSpace(prod.Pharmacy.Governorate)
                        ? prod.Pharmacy.Governorate
                        : "القاهرة";
                }

                if (prod.ListingFlow == ListingFlows.DirectC2C && prod.ShippingFee > 0m && prod.OriginalPharmacyPrice > 0m)
                {
                    prod.ShippingFee = 0m;
                    prod.PlatformFee = prod.SellerPrice > 0m
                        ? Math.Round(prod.OriginalPharmacyPrice * 0.05m, 2, MidpointRounding.AwayFromZero)
                        : 0m;
                    prod.FinalBeneficiaryPrice = prod.SellerPrice > 0m
                        ? Math.Round(prod.SellerPrice + prod.PlatformFee, 2, MidpointRounding.AwayFromZero)
                        : 0m;
                }
            }

            if (pharmaciesNeedingGov.Count > 0 || productsNeedingMigration.Count > 0)
            {
                context.SaveChanges();
            }
        }

        private static User CreateUser(IPasswordHasher<User> passwordHasher, string fullName, string email,
            string phone, string nationalId, string role, string password)
        {
            var user = new User
            {
                FullName = fullName,
                Email = email,
                PhoneNumber = phone,
                NationalId = nationalId,
                Role = role,
                CreatedAt = DateTime.UtcNow,
                IsActive = true,
                EmailConfirmed = true
            };

            user.PasswordHash = passwordHasher.HashPassword(user, password);
            return user;
        }
    }
}
