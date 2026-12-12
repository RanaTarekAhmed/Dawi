using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Dawi.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    [Authorize]
    public class DonationController : Controller
    {
        private static readonly string[] ProhibitedKeywords = { "انسولين", "أنسولين", "insulin", "مطعوم", "لقاح", "vaccine", "مخدر", "جدول" };

        private readonly DawiContext _context;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly IPricingCalculator _pricingCalculator;
        private readonly INotificationService _notificationService;

        public DonationController(
            DawiContext context,
            IWebHostEnvironment webHostEnvironment,
            IPricingCalculator pricingCalculator,
            INotificationService notificationService)
        {
            _context = context;
            _webHostEnvironment = webHostEnvironment;
            _pricingCalculator = pricingCalculator;
            _notificationService = notificationService;
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // GET: /Donation
        [HttpGet]
        [Authorize(Roles = Roles.Donor + "," + Roles.Admin)]
        public async Task<IActionResult> Index(string? status)
        {
            var query = _context.Products
                .AsNoTracking()
                .Include(p => p.Pharmacy)
                .Include(p => p.Donor)
                .AsQueryable();

            if (User.IsInRole(Roles.Donor))
            {
                query = query.Where(p => p.DonorId == CurrentUserId);
            }

            var allUserDonations = await query
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync();

            ViewBag.TotalDonations = allUserDonations.Count;
            ViewBag.ApprovedCount = allUserDonations.Count(p => p.Status == ProductStatus.Approved);
            ViewBag.PendingCount = allUserDonations.Count(p =>
                p.Status == ProductStatus.AdminPending || p.Status == ProductStatus.Pending);
            ViewBag.RejectedCount = allUserDonations.Count(p => p.Status == ProductStatus.Rejected);
            ViewBag.CompletedCount = await _context.Requests
                .CountAsync(r => (User.IsInRole(Roles.Admin) || r.Product.DonorId == CurrentUserId) && r.CollectedAt != null);

            var filteredDonations = string.IsNullOrWhiteSpace(status)
                ? allUserDonations
                : allUserDonations.Where(p => p.Status == status).ToList();

            ViewBag.CurrentStatus = status;
            return View(filteredDonations);
        }

        // GET: /Donation/Details/5
        [HttpGet]
        [Authorize(Roles = Roles.Donor + "," + Roles.Admin)]
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var product = await _context.Products
                .AsNoTracking()
                .Include(p => p.Pharmacy)
                .Include(p => p.Donor)
                .Include(p => p.Requests)
                    .ThenInclude(r => r.Beneficiary)
                .FirstOrDefaultAsync(p => p.ProductId == id);

            if (product == null)
                return NotFound();

            if (User.IsInRole(Roles.Donor) && product.DonorId != CurrentUserId)
                return Forbid();

            return View(product);
        }

        // GET: /Donation/Create
        [HttpGet]
        [Authorize(Roles = Roles.Donor)]
        public async Task<IActionResult> Create()
        {
            await LoadDonationFormLookupsAsync();
            return View(new ProductViewModel
            {
                TargetAudience = MedicalCategories.Audiences.Human,
                Category = "أدوية حسب الأمراض",
                SubCategory = "أمراض مزمنة (ضغط / سكر / قلب)",
                ExpiryDate = DateTime.Today.AddMonths(6),
                Quantity = 1,
                IsFreeDonation = true
            });
        }

        private IQueryable<Product> EditableListings() => _context.Products.Where(p =>
            p.DonorId == CurrentUserId && (p.Status == ProductStatus.AdminPending || p.Status == ProductStatus.Pending));

        [HttpGet, Authorize(Roles = Roles.Donor)]
        public async Task<IActionResult> Edit(int id)
        {
            var p = await EditableListings().AsNoTracking().FirstOrDefaultAsync(p => p.ProductId == id);
            if (p == null) return NotFound();
            ViewBag.EditId = id;
            await LoadDonationFormLookupsAsync(p.PharmacyId);
            return View("Create", new ProductViewModel {
                ProductName = p.ProductName, TargetAudience = p.TargetAudience, Category = p.Category,
                SubCategory = p.SubCategory, Quantity = p.Quantity, ExpiryDate = p.ExpiryDate.ToDateTime(TimeOnly.MinValue),
                PharmacyId = p.PharmacyId, IsFreeDonation = p.SellerPrice == 0, OriginalPharmacyPrice = p.OriginalPharmacyPrice,
                SellerPrice = p.SellerPrice, Governorate = p.Governorate, SellerPickupAddress = p.SellerPickupAddress
            });
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Donor)]
        public Task<IActionResult> Edit(int id, ProductViewModel model, IFormFile? imageFile) =>
            SaveListing(model, imageFile, id);

        // POST: /Donation/Create
        [HttpPost]
        [Authorize(Roles = Roles.Donor)]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Create(ProductViewModel model, IFormFile? imageFile) => SaveListing(model, imageFile, null);

        private async Task<IActionResult> SaveListing(ProductViewModel model, IFormFile? imageFile, int? editId)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            Product? existing = null;
            if (editId.HasValue)
            {
                existing = await EditableListings().FirstOrDefaultAsync(p => p.ProductId == editId);
                if (existing == null) return NotFound();
                ViewBag.EditId = editId;
            }

            if (!string.IsNullOrWhiteSpace(model.ProductName) &&
                ProhibitedKeywords.Any(k => model.ProductName.Contains(k, StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(nameof(model.ProductName),
                    "عذراً، لا يمكن التبرع بأدوية الثلاجة (مثل الأنسولين واللقاحات) أو أدوية الجدول.");
            }

            if (!MedicalCategories.Audiences.IsValid(model.TargetAudience))
            {
                ModelState.AddModelError(nameof(model.TargetAudience), "يرجى اختيار الفئة المستهدفة (بشري أو بيطري).");
            }

            if (!MedicalCategories.IsValidCategory(model.TargetAudience, model.Category))
            {
                ModelState.AddModelError(nameof(model.Category), "يرجى اختيار تصنيف طبي صحيح من القائمة.");
            }
            else
            {
                var expectedSubs = MedicalCategories.GetSubCategories(model.TargetAudience, model.Category);
                if (expectedSubs.Count > 0)
                {
                    if (!MedicalCategories.IsValidSubCategory(model.TargetAudience, model.Category, model.SubCategory))
                    {
                        ModelState.AddModelError(nameof(model.SubCategory), "يرجى اختيار التخصص الفرعي المناسب.");
                    }
                }
                else
                {
                    model.SubCategory = null;
                }
            }

            var listingFlow = MedicalCategories.GetListingFlow(model.Category);

            if (listingFlow == ListingFlows.PharmacyMediated)
            {
                if (model.ExpiryDate.Date < DateTime.Today.AddMonths(3))
                {
                    ModelState.AddModelError(nameof(model.ExpiryDate),
                        "يجب أن يكون تاريخ صلاحية الأدوية سارياً لمدة 3 أشهر على الأقل من تاريخ اليوم.");
                }
            }
            else if (model.ExpiryDate.Date < DateTime.Today)
            {
                ModelState.AddModelError(nameof(model.ExpiryDate),
                    "لا يمكن إضافة منتج منتهي الصلاحية.");
            }

            Pharmacy? pharmacy = null;
            if (listingFlow == ListingFlows.PharmacyMediated)
            {
                if (!model.PharmacyId.HasValue)
                {
                    ModelState.AddModelError(nameof(model.PharmacyId),
                        "الأدوية والمكملات لا يمكن تبادلها مباشرة، يرجى اختيار صيدلية معتمدة لاستلامها وفحصها.");
                }
                else
                {
                    pharmacy = await _context.Pharmacies
                        .FirstOrDefaultAsync(p => p.PharmacyId == model.PharmacyId.Value && p.IsVerified);

                    if (pharmacy == null)
                    {
                        ModelState.AddModelError(nameof(model.PharmacyId), "يرجى اختيار صيدلية معتمدة للمراجعة.");
                    }
                }
            }
            else if (model.PharmacyId.HasValue)
            {
                pharmacy = await _context.Pharmacies
                    .FirstOrDefaultAsync(p => p.PharmacyId == model.PharmacyId.Value && p.IsVerified);

                if (pharmacy == null)
                {
                    ModelState.AddModelError(nameof(model.PharmacyId), "الصيدلية المختارة غير معتمدة.");
                }
            }

            var resolvedGovernorate = string.Empty;
            if (EgyptianGovernorates.IsValid(model.Governorate))
            {
                resolvedGovernorate = model.Governorate.Trim();
            }
            else if (pharmacy != null && !string.IsNullOrWhiteSpace(pharmacy.Governorate))
            {
                resolvedGovernorate = pharmacy.Governorate;
            }
            else
            {
                ModelState.AddModelError(nameof(model.Governorate), "يرجى اختيار المحافظة.");
            }

            var effectiveSellerPrice = model.IsFreeDonation ? 0m : model.SellerPrice;
            var pricing = _pricingCalculator.Calculate(listingFlow, model.OriginalPharmacyPrice, effectiveSellerPrice);
            if (!model.IsFreeDonation && pricing.SellerPrice <= 0)
                ModelState.AddModelError(nameof(model.SellerPrice), "أدخل سعراً موجباً للعرض المخفض أو اختر التبرع المجاني.");
            if (!pricing.IsValid)
            {
                ModelState.AddModelError(nameof(model.SellerPrice), pricing.ErrorMessage ?? "بيانات التسعير غير صالحة.");
            }

            if (!ModelState.IsValid)
            {
                await LoadDonationFormLookupsAsync(model.PharmacyId);
                return View("Create", model);
            }

            string? imageUrl = null;
            if (imageFile != null && imageFile.Length > 0)
            {
                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                var ext = Path.GetExtension(imageFile.FileName).ToLowerInvariant();

                if (!allowedExtensions.Contains(ext))
                {
                    ModelState.AddModelError("imageFile", "يرجى رفع صورة بصيغة صحيحة (JPG, PNG, WEBP).");
                    await LoadDonationFormLookupsAsync(model.PharmacyId);
                    return View("Create", model);
                }

                var webRoot = string.IsNullOrWhiteSpace(_webHostEnvironment.WebRootPath)
                    ? Path.Combine(_webHostEnvironment.ContentRootPath, "wwwroot")
                    : _webHostEnvironment.WebRootPath;
                string uploadsFolder = Path.Combine(webRoot, "images", "products");
                Directory.CreateDirectory(uploadsFolder);

                string uniqueFileName = $"{Guid.NewGuid()}{ext}";
                string filePath = Path.Combine(uploadsFolder, uniqueFileName);

                await using (var fileStream = new FileStream(filePath, FileMode.Create))
                {
                    await imageFile.CopyToAsync(fileStream);
                }

                imageUrl = "/images/products/" + uniqueFileName;
            }

            var product = existing ?? new Product { DonorId = CurrentUserId, CreatedAt = DateTime.UtcNow };
            product.ProductName = model.ProductName.Trim();
            product.TargetAudience = model.TargetAudience;
            product.Category = model.Category;
            product.SubCategory = model.SubCategory;
            product.ListingFlow = listingFlow;
            pricing.ApplyTo(product);
            product.Governorate = resolvedGovernorate;
            product.SellerPickupAddress = model.SellerPickupAddress?.Trim();
            product.Quantity = model.Quantity;
            product.ExpiryDate = DateOnly.FromDateTime(model.ExpiryDate);
            product.ProductImageUrl = imageUrl ?? product.ProductImageUrl;
            product.PharmacyId = pharmacy?.PharmacyId;
            product.Status = ProductStatus.AdminPending;
            if (existing == null) _context.Products.Add(product);
            await _context.SaveChangesAsync();

            await WriteAuditAsync(
                existing == null ? "DonationCreated" : "DonationEdited",
                nameof(Product),
                product.ProductId,
                $"Product: {product.ProductName}, Audience: {product.TargetAudience}, Flow: {product.ListingFlow}, Qty: {product.Quantity}, FinalPrice: {product.FinalBeneficiaryPrice:0.00}");

            var targetLabel = pharmacy != null
                ? $"لصالح صيدلية {pharmacy.PharmacyName}"
                : "تبادل مباشر (C2C)";

            await _notificationService.QueueRoleAsync(
                Roles.Admin,
                "عرض جديد ينتظر المراجعة الإدارية",
                $"تمت إضافة '{product.ProductName}' (الكمية: {product.Quantity} — {targetLabel}). يرجى المراجعة.",
                "/Admin/Products");

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            await _notificationService.DispatchQueuedAsync();

            TempData["SuccessMessage"] = listingFlow == ListingFlows.DirectC2C && pharmacy == null
                ? "تم إرسال عرض الجهاز/المستلزم الطبي بنجاح وهو الآن قيد المراجعة الإدارية قبل النشر المباشر."
                : "تم إرسال عرضك بنجاح وهو الآن قيد المراجعة الإدارية، ثم سيُحال للصيدلية لفحصه.";

            return RedirectToAction(nameof(Index));
        }

        // POST: /Donation/ConfirmDirectDelivery/5
        [HttpPost]
        [Authorize(Roles = Roles.Donor)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmDirectDelivery(int requestId)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var request = await _context.Requests
                .Include(r => r.Product)
                .FirstOrDefaultAsync(r => r.RequestId == requestId && r.Product.DonorId == CurrentUserId);

            if (request == null)
                return NotFound();

            if (request.Product.ListingFlow != ListingFlows.DirectC2C || request.Product.PharmacyId.HasValue)
            {
                TempData["ErrorMessage"] = "تأكيد التسليم للمنتجات المرتبطة بصيدلية يتم من خلال الصيدلي المختص.";
                return RedirectToAction(nameof(Details), new { id = request.ProductId });
            }

            if (request.Status == RequestStatus.Cancelled || request.Status == RequestStatus.Rejected || request.RejectionReason != null || request.CollectedAt != null)
            {
                TempData["ErrorMessage"] = "لا يمكن تأكيد تسليم هذا الطلب.";
                return RedirectToAction(nameof(Details), new { id = request.ProductId });
            }

            if (request.FeeAmount > 0 && !request.IsPaid)
            {
                TempData["ErrorMessage"] = "لم يتم دفع قيمة الطلب من المستفيد بعد.";
                return RedirectToAction(nameof(Details), new { id = request.ProductId });
            }

            var now = DateTime.UtcNow;
            request.Status = RequestStatus.Collected;
            request.CollectionDate ??= now;
            request.CollectedAt = now;

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم تأكيد تسليم طلبك",
                $"أكد البائع تسليم '{request.Product.ProductName}' إليك بنجاح.",
                "/Request/MyRequests");

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            await _notificationService.DispatchQueuedAsync();
            TempData["SuccessMessage"] = "تم تأكيد التسليم المباشر بنجاح.";
            return RedirectToAction(nameof(Details), new { id = request.ProductId });
        }

        // POST: /Donation/RejectDirectRequest
        [HttpPost]
        [Authorize(Roles = Roles.Donor)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectDirectRequest(int requestId, string? reason)
        {
            var request = await _context.Requests
                .Include(r => r.Product)
                .FirstOrDefaultAsync(r => r.RequestId == requestId && r.Product.DonorId == CurrentUserId);

            if (request == null)
                return NotFound();

            if (request.Product.ListingFlow != ListingFlows.DirectC2C || request.Product.PharmacyId.HasValue)
            {
                TempData["ErrorMessage"] = "رفض الطلبات المرتبطة بصيدلية يتم من خلال الصيدلي المختص.";
                return RedirectToAction(nameof(Details), new { id = request.ProductId });
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["ErrorMessage"] = "يرجى كتابة سبب رفض الطلب لإبلاغ المستفيد.";
                return RedirectToAction(nameof(Details), new { id = request.ProductId });
            }

            if (request.RejectionReason != null ||
                request.CollectedAt != null ||
                (request.Status != RequestStatus.Pending && request.Status != RequestStatus.Approved))
            {
                TempData["ErrorMessage"] = "لا يمكن رفض هذا الطلب.";
                return RedirectToAction(nameof(Details), new { id = request.ProductId });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            var cleanReason = reason.Trim();
            var updatedRows = await _context.Requests
                .Where(r => r.RequestId == request.RequestId && !r.IsPaid && r.CollectedAt == null
                    && (r.Status == RequestStatus.Pending || r.Status == RequestStatus.Approved))
                .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, RequestStatus.Rejected)
                    .SetProperty(r => r.RejectionReason, cleanReason));
            if (updatedRows != 1)
            {
                TempData["ErrorMessage"] = "تغيّرت حالة الطلب ولا يمكن إرجاع الكمية.";
                return RedirectToAction(nameof(Details), new { id = request.ProductId });
            }
            await SolidarityFund.ReleaseAsync(_context, request.RequestId);


            await _context.Products
                .Where(p => p.ProductId == request.ProductId)
                .ExecuteUpdateAsync(update => update.SetProperty(
                    p => p.Quantity, p => p.Quantity + request.RequestedQuantity));

            await WriteAuditAsync(
                "DirectRequestRejected",
                nameof(Request),
                request.RequestId,
                $"Rejected by seller. Reason: {cleanReason}");

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم رفض طلبك",
                $"تم رفض طلبك المباشر للمنتج '{request.Product.ProductName}'. السبب: {cleanReason}",
                "/Request/MyRequests");

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            await _notificationService.DispatchQueuedAsync();

            TempData["SuccessMessage"] = "تم رفض الطلب وإرجاع الكمية للمخزون وإبلاغ المستفيد.";
            return RedirectToAction(nameof(Details), new { id = request.ProductId });
        }

        // POST: /Donation/Cancel/5
        [HttpPost]
        [Authorize(Roles = Roles.Donor)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id)
        {
            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductId == id && p.DonorId == CurrentUserId);

            if (product == null)
                return NotFound();

            if (product.Status != ProductStatus.Pending && product.Status != ProductStatus.AdminPending)
            {
                TempData["ErrorMessage"] = "لا يمكن إلغاء التبرع بعد مراجعته.";
                return RedirectToAction(nameof(Index));
            }

            _context.Products.Remove(product);
            await WriteAuditAsync("DonationCancelled", nameof(Product), id, $"Cancelled by donor: {product.ProductName}");
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "تم إلغاء التبرع بنجاح.";
            return RedirectToAction(nameof(Index));
        }

        private async Task LoadDonationFormLookupsAsync(int? selectedPharmacyId = null)
        {
            var verifiedPharmacies = await _context.Pharmacies
                .AsNoTracking()
                .Where(p => p.IsVerified)
                .OrderBy(p => p.PharmacyName)
                .ToListAsync();

            ViewBag.Pharmacies = new SelectList(verifiedPharmacies, "PharmacyId", "PharmacyName", selectedPharmacyId);
            ViewBag.PharmacyGovernorates = verifiedPharmacies.ToDictionary(p => p.PharmacyId, p => p.Governorate);
            ViewBag.Governorates = EgyptianGovernorates.All;
            ViewBag.PricingOptions = _pricingCalculator.Options;
            ViewBag.Taxonomy = MedicalCategories.AllDefinitions;
        }

        private Task WriteAuditAsync(string action, string entityName, int entityId, string? details) =>
            _context.AuditLogs.AddAsync(new AuditLog
            {
                UserId = CurrentUserId,
                Action = action,
                EntityName = entityName,
                EntityId = entityId.ToString(),
                Details = details,
                CreatedAt = DateTime.UtcNow
            }).AsTask();
    }
}
