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
            var services = scope.ServiceProvider;

            var context = services.GetRequiredService<DawiContext>();
            var configuration = services.GetRequiredService<IConfiguration>();
            var environment = services.GetRequiredService<IWebHostEnvironment>();
            var passwordHasher = services.GetRequiredService<IPasswordHasher<User>>();
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Dawi.Data.DbInitializer");

            context.Database.Migrate();

            SeedAdmin(context, passwordHasher, configuration, logger);

            // Demo data is only created for local development and only when explicitly enabled.
            // It must never run on production because the demo accounts use well-known passwords.
            if (environment.IsDevelopment() && configuration.GetValue<bool>("SeedDemoData"))
            {
                SeedDemoData(context, passwordHasher, logger);
            }

            // Idempotent data fixes for databases upgraded from earlier versions.
            BackfillLegacyData(context, services.GetRequiredService<Dawi.Services.IPricingCalculator>());
        }

        private static void BackfillLegacyData(DawiContext context, Dawi.Services.IPricingCalculator calculator)
        {
            var pharmaciesNeedingGov = context.Pharmacies
                .Where(p => p.Governorate == string.Empty)
                .ToList();
            foreach (var pharmacy in pharmaciesNeedingGov)
            {
                pharmacy.Governorate = EgyptianGovernorates.IsValid(pharmacy.City)
                    ? pharmacy.City.Trim()
                    : "القاهرة";
            }

            var productsNeedingMigration = context.Products
                .Include(p => p.Pharmacy)
                .Where(p => p.Governorate == string.Empty
                         || p.ShippingFee > 0m || (p.ListingFlow == ListingFlows.PharmacyMediated
                             && p.SellerPrice > 0 && p.FinalBeneficiaryPrice >= p.OriginalPharmacyPrice))
                .ToList();
            foreach (var product in productsNeedingMigration)
            {
                if (string.IsNullOrWhiteSpace(product.Governorate))
                {
                    product.Governorate = product.Pharmacy != null && !string.IsNullOrWhiteSpace(product.Pharmacy.Governorate)
                        ? product.Pharmacy.Governorate
                        : "القاهرة";
                }

                if (product.ShippingFee > 0 || product.FinalBeneficiaryPrice >= product.OriginalPharmacyPrice)
                {
                    var pricing = calculator.Calculate(product.ListingFlow, product.OriginalPharmacyPrice, product.SellerPrice);
                    if (pricing.IsValid)
                    {
                        product.PharmacyCommission = pricing.PharmacyCommission;
                        product.PlatformFee = pricing.PlatformFee;
                        product.PharmacyPurchaseCost = pricing.PharmacyPurchaseCost;
                        product.FinalBeneficiaryPrice = pricing.FinalBeneficiaryPrice;
                        product.ShippingFee = 0;
                    }
                }
            }

            if (pharmaciesNeedingGov.Count > 0 || productsNeedingMigration.Count > 0)
            {
                context.SaveChanges();
            }
        }

        /// <summary>
        /// Creates the administrator from server-side configuration (Admin:Email / Admin:Password).
        /// The credentials are never stored in the repository; on the hosting panel they are
        /// provided as Admin__Email and Admin__Password environment variables.
        /// </summary>
        private static void SeedAdmin(
            DawiContext context,
            IPasswordHasher<User> passwordHasher,
            IConfiguration configuration,
            ILogger logger)
        {
            var email = configuration["Admin:Email"]?.Trim();
            var password = configuration["Admin:Password"];

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                logger.LogWarning(
                    "Admin account was not seeded. Configure Admin:Email and Admin:Password " +
                    "(Admin__Email and Admin__Password environment variables) to create the administrator.");
                return;
            }

            if (!email.Contains('@'))
            {
                logger.LogError("Admin:Email '{Email}' is not a valid email address. Admin account was not seeded.", email);
                return;
            }

            if (password.Length < 8)
            {
                logger.LogError("Admin:Password must be at least 8 characters. Admin account was not seeded.");
                return;
            }

            var existing = context.Users.FirstOrDefault(u => u.Email == email);
            if (existing == null)
            {
                var nationalId = configuration["Admin:NationalId"]?.Trim();
                if (string.IsNullOrWhiteSpace(nationalId) ||
                    nationalId.Length != 14 ||
                    !nationalId.All(char.IsDigit))
                {
                    nationalId = "00000000000000";
                }

                var admin = CreateUser(
                    passwordHasher,
                    configuration["Admin:FullName"]?.Trim() is { Length: > 0 } fullName ? fullName : "مدير داوي",
                    email,
                    configuration["Admin:PhoneNumber"]?.Trim() ?? "01000000000",
                    nationalId,
                    Roles.Admin,
                    password);

                context.Users.Add(admin);
                context.SaveChanges();

                logger.LogInformation("Administrator account '{Email}' was created.", email);
                return;
            }

            var changed = false;

            if (existing.Role != Roles.Admin)
            {
                existing.Role = Roles.Admin;
                changed = true;
            }

            if (!existing.IsActive)
            {
                existing.IsActive = true;
                changed = true;
            }

            if (!existing.EmailConfirmed)
            {
                existing.EmailConfirmed = true;
                changed = true;
            }

            // Optional: keep the password in sync with the hosting environment.
            // Enable Admin__SyncPasswordOnStartup=true only while (re)setting the password.
            if (configuration.GetValue<bool>("Admin:SyncPasswordOnStartup"))
            {
                existing.PasswordHash = passwordHasher.HashPassword(existing, password);
                changed = true;
            }

            if (changed)
            {
                context.SaveChanges();
                logger.LogInformation("Administrator account '{Email}' was updated from server configuration.", email);
            }
        }

        private static void SeedDemoData(
            DawiContext context,
            IPasswordHasher<User> passwordHasher,
            ILogger logger)
        {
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
                        PharmacyCommission = 5m,
                        PlatformFee = 5m,
                        PharmacyPurchaseCost = 40m,
                        FinalBeneficiaryPrice = 40m,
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
                        PharmacyCommission = 5m,
                        PlatformFee = 5m,
                        PharmacyPurchaseCost = 40m,
                        FinalBeneficiaryPrice = 40m,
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

            logger.LogInformation("Demo data seeding is enabled (SeedDemoData=true) in the Development environment.");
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
