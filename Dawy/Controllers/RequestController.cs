using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Dawi.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    [Authorize]
    public class RequestController : Controller
    {
        private readonly DawiContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly IPricingCalculator _pricingCalculator;
        private readonly INotificationService _notificationService;

        public RequestController(
            DawiContext context,
            IWebHostEnvironment environment,
            IPricingCalculator pricingCalculator,
            INotificationService notificationService)
        {
            _context = context;
            _environment = environment;
            _pricingCalculator = pricingCalculator;
            _notificationService = notificationService;
        }

        // GET: /Request/Create?productId=5
        [HttpGet]
        [Authorize(Roles = Roles.Beneficiary)]
        public async Task<IActionResult> Create(int productId)
        {
            var product = await GetAvailableProductAsync(productId);
            if (product == null)
                return NotFound();

            var model = new RequestViewModel
            {
                DeliveryMethod = product.PharmacyId.HasValue
                    ? DeliveryMethods.PharmacyPickup
                    : DeliveryMethods.SelfPickup,
                Quantity = 1
            };
            PopulateProductDisplayFields(model, product);
            return View(model);
        }

        // POST: /Request/Create
        [HttpPost]
        [Authorize(Roles = Roles.Beneficiary)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(RequestViewModel model)
        {
            var product = await GetAvailableProductAsync(model.ProductId);
            if (product == null)
                return NotFound();

            PopulateProductDisplayFields(model, product);

            if (model.RequiresPrescription &&
                model.PrescriptionImage is not { Length: > 0 })
            {
                ModelState.AddModelError(
                    nameof(model.PrescriptionImage),
                    "صورة الروشتة مطلوبة للأدوية الطبية.");
            }

            if (!DeliveryMethods.IsValid(model.DeliveryMethod))
            {
                ModelState.AddModelError(nameof(model.DeliveryMethod), "يرجى اختيار طريقة الاستلام أو التوصيل.");
            }
            else
            {
                if (!product.PharmacyId.HasValue && model.DeliveryMethod == DeliveryMethods.PharmacyPickup)
                    model.DeliveryMethod = DeliveryMethods.SelfPickup;
                else if (product.PharmacyId.HasValue && model.DeliveryMethod == DeliveryMethods.SelfPickup)
                    model.DeliveryMethod = DeliveryMethods.PharmacyPickup;
            }

            if (model.DeliveryMethod == DeliveryMethods.HomeDelivery)
            {
                if (!EgyptianGovernorates.IsValid(model.Governorate))
                {
                    ModelState.AddModelError(nameof(model.Governorate),
                        "يرجى اختيار المحافظة عند طلب التوصيل للمنزل.");
                }

                if (string.IsNullOrWhiteSpace(model.DeliveryAddress))
                {
                    ModelState.AddModelError(nameof(model.DeliveryAddress),
                        "عنوان التوصيل مطلوب عند اختيار التوصيل للمنزل.");
                }
            }

            // Validate the uploaded prescription image
            if (model.PrescriptionImage != null)
            {
                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                var extension = Path.GetExtension(model.PrescriptionImage.FileName)
                    .ToLowerInvariant();

                if (!allowedExtensions.Contains(extension))
                {
                    ModelState.AddModelError(
                        nameof(model.PrescriptionImage),
                        "يسمح فقط بملفات JPG أو JPEG أو PNG أو WEBP.");
                }

                if (model.PrescriptionImage.Length > 5 * 1024 * 1024)
                {
                    ModelState.AddModelError(
                        nameof(model.PrescriptionImage),
                        "حجم صورة الروشتة يجب ألا يتجاوز 5 ميجابايت.");
                }
            }

            if (!ModelState.IsValid)
                return View(model);

            if (model.Quantity > product.Quantity)
            {
                ModelState.AddModelError(
                    nameof(model.Quantity),
                    "الكمية المطلوبة أكبر من الكمية المتاحة.");
                return View(model);
            }

            var userId = GetCurrentUserId();

            var alreadyRequested = await _context.Requests.AnyAsync(r =>
                r.ProductId == model.ProductId &&
                r.BeneficiaryId == userId &&
                (r.Status == RequestStatus.Pending ||
                 r.Status == RequestStatus.Approved));

            if (alreadyRequested)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "لديك طلب قائم بالفعل على هذا المنتج.");
                return View(model);
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            // Atomic stock reservation prevents two beneficiaries from taking the last quantity
            var reserved = await _context.Products
                .Where(p => p.ProductId == model.ProductId &&
                            p.Status == ProductStatus.Approved &&
                            (p.ListingFlow == ListingFlows.DirectC2C || (p.Pharmacy != null && p.Pharmacy.IsVerified)) &&
                            p.Quantity >= model.Quantity)
                .ExecuteUpdateAsync(update => update.SetProperty(
                    p => p.Quantity, p => p.Quantity - model.Quantity));

            if (reserved == 0)
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError(
                    nameof(model.Quantity),
                    "عذراً، الكمية المطلوبة لم تعد متاحة.");

                product = await GetAvailableProductAsync(model.ProductId);
                if (product == null)
                {
                    TempData["Error"] = "عذراً، نفدت الكمية المتاحة من هذا المنتج للتو.";
                    return RedirectToAction("Details", "Category", new { id = model.ProductId });
                }

                ViewBag.Product = product;
                model.AvailableQuantity = product.Quantity;
                return View(model);
            }

            // Save prescription image to wwwroot/uploads/prescriptions
            if (model.PrescriptionImage != null)
            {
                var webRoot = string.IsNullOrWhiteSpace(_environment.WebRootPath)
                    ? Path.Combine(_environment.ContentRootPath, "wwwroot")
                    : _environment.WebRootPath;

                var uploadsFolder = Path.Combine(webRoot, "uploads", "prescriptions");
                Directory.CreateDirectory(uploadsFolder);

                var fileName = $"{Guid.NewGuid()}{Path.GetExtension(model.PrescriptionImage.FileName)}";
                var filePath = Path.Combine(uploadsFolder, fileName);

                await using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await model.PrescriptionImage.CopyToAsync(stream);
                }

                model.PrescriptionImageUrl = $"/uploads/prescriptions/{fileName}";
            }

            var orderPricing = _pricingCalculator.CalculateOrderTotal(
                product, model.Quantity, model.DeliveryMethod, model.Governorate);
            var isDirectWithoutPharmacy = product.ListingFlow == ListingFlows.DirectC2C && !product.PharmacyId.HasValue;

            _context.Requests.Add(new Request
            {
                BeneficiaryId = userId,
                ProductId = model.ProductId,
                RequestedQuantity = model.Quantity,
                PrescriptionImageUrl = model.PrescriptionImageUrl,
                DeliveryMethod = orderPricing.DeliveryMethod,
                Governorate = orderPricing.DestinationGovernorate,
                DeliveryAddress = orderPricing.DeliveryMethod == DeliveryMethods.HomeDelivery
                    ? model.DeliveryAddress?.Trim()
                    : null,
                RequestDate = DateTime.UtcNow,
                Status = isDirectWithoutPharmacy ? RequestStatus.Approved : RequestStatus.Pending,
                ShippingFee = orderPricing.ShippingFee,
                FeeAmount = orderPricing.TotalFee,
                IsPaid = false
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            if (isDirectWithoutPharmacy)
            {
                await _notificationService.NotifyUsersAsync(
                    new[] { product.DonorId },
                    "طلب مباشر جديد على منتجك",
                    $"طلب أحد المستفيدين {model.Quantity} من '{product.ProductName}' للتبادل المباشر.",
                    $"/Donation/Details/{product.ProductId}");
            }
            else if (product.PharmacyId.HasValue)
            {
                var pharmacistId = await _context.Pharmacies
                    .Where(p => p.PharmacyId == product.PharmacyId.Value)
                    .Select(p => p.PharmacistId)
                    .FirstOrDefaultAsync();

                if (pharmacistId.HasValue)
                {
                    await _notificationService.NotifyUsersAsync(
                        new[] { pharmacistId.Value },
                        "طلب جديد على منتج في صيدليتك",
                        $"طلب المستفيد {model.Quantity} من '{product.ProductName}'. راجع الطلبات وحدد موعد الاستلام.",
                        "/Request/PharmacyRequests");
                }
            }

            TempData["Success"] = isDirectWithoutPharmacy && orderPricing.TotalFee > 0
                ? "تم تسجيل طلبك المباشر بنجاح! يمكنك إتمام الدفع الآن من صفحة المدفوعات."
                : "تم إرسال طلبك بنجاح.";
            return RedirectToAction(nameof(MyRequests));
        }

        // GET: /Request/MyRequests
        [HttpGet]
        [Authorize(Roles = Roles.Beneficiary)]
        public async Task<IActionResult> MyRequests()
        {
            var userId = GetCurrentUserId();

            var requests = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .Where(r => r.BeneficiaryId == userId)
                .OrderByDescending(r => r.RequestDate)
                .ToListAsync();

            return View(requests);
        }

        // POST: /Request/Cancel/5
        [HttpPost]
        [Authorize(Roles = Roles.Beneficiary)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id)
        {
            var userId = GetCurrentUserId();

            var request = await _context.Requests
                .FirstOrDefaultAsync(r =>
                    r.RequestId == id && r.BeneficiaryId == userId);

            if (request == null)
                return NotFound();

            if ((request.Status != RequestStatus.Pending &&
                 request.Status != RequestStatus.Approved) ||
                request.CollectionDate != null ||
                request.CollectedAt != null ||
                request.IsPaid)
            {
                TempData["Error"] = "لا يمكن إلغاء هذا الطلب.";
                return RedirectToAction(nameof(MyRequests));
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            var updatedRows = await _context.Requests
                .Where(r => r.RequestId == request.RequestId && !r.IsPaid && r.CollectedAt == null && r.CollectionDate == null
                    && (r.Status == RequestStatus.Pending || r.Status == RequestStatus.Approved))
                .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, RequestStatus.Cancelled));
            if (updatedRows != 1)
            {
                TempData["Error"] = "تغيّرت حالة الطلب ولا يمكن إرجاع الكمية.";
                return RedirectToAction(nameof(MyRequests));
            }
            await SolidarityFund.ReleaseAsync(_context, request.RequestId);
            await ReturnToStockAsync(request.ProductId, request.RequestedQuantity);


            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = "تم إلغاء الطلب وإرجاع الكمية للمخزون.";
            return RedirectToAction(nameof(MyRequests));
        }

        // GET: /Request/PharmacyRequests
        [HttpGet]
        [Authorize(Roles = Roles.Pharmacist + "," + Roles.Admin)]
        public async Task<IActionResult> PharmacyRequests()
        {
            var requestsQuery = _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .Include(r => r.Beneficiary)
                .AsQueryable();

            if (!User.IsInRole(Roles.Admin))
            {
                var pharmacyIds = await GetMyPharmacyIdsAsync();

                requestsQuery = requestsQuery.Where(r =>
                    r.Product.PharmacyId.HasValue &&
                    pharmacyIds.Contains(r.Product.PharmacyId.Value));
            }

            var requests = await requestsQuery
                .OrderByDescending(r => r.RequestDate)
                .ToListAsync();

            return View(requests);
        }

        // POST: /Request/ConfirmPickup/5
        [HttpPost]
        [Authorize(Roles = Roles.Pharmacist + "," + Roles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmPickup(int id)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var request = await GetMyPharmacyRequestAsync(id);
            if (request == null)
                return NotFound();

            if (request.RejectionReason != null || request.CollectedAt != null ||
                (request.Status != RequestStatus.Approved &&
                 request.Status != RequestStatus.Pending))
            {
                TempData["Error"] = "لا يمكن تأكيد استلام هذا الطلب.";
                return RedirectToAction(nameof(PharmacyRequests));
            }

            if (request.FeeAmount > 0 && !request.IsPaid)
            {
                TempData["Error"] = "لم يتم دفع الرسوم المطلوبة لهذا الطلب بعد.";
                return RedirectToAction(nameof(PharmacyRequests));
            }

            var now = DateTime.UtcNow;
            request.Status = RequestStatus.Collected;
            request.CollectionDate ??= now;
            request.CollectedAt = now;

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم تأكيد تسليم طلبك",
                $"تم تسليم '{request.Product.ProductName}' إليك بنجاح. نتمنى لك دوام الصحة.",
                "/Request/MyRequests");

            if (request.Product.DonorId != request.BeneficiaryId &&
                (request.Product.ListingFlow == ListingFlows.PharmacyMediated || request.Product.PharmacyId.HasValue))
            {
                await _notificationService.QueueUsersAsync(
                    new[] { request.Product.DonorId },
                    "تم تسليم تبرعك",
                    $"تم تسليم '{request.Product.ProductName}' إلى المستفيد بنجاح. شكراً لمساهمتك.",
                    $"/Donation/Details/{request.ProductId}");
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            await _notificationService.DispatchQueuedAsync();

            TempData["Success"] = "تم تأكيد تسليم الطلب للمستفيد.";
            return RedirectToAction(nameof(PharmacyRequests));
        }

        // POST: /Request/Reject/5
        [HttpPost]
        [Authorize(Roles = Roles.Pharmacist + "," + Roles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(int id, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "يرجى كتابة سبب الرفض.";
                return RedirectToAction(nameof(PharmacyRequests));
            }

            var request = await GetMyPharmacyRequestAsync(id);
            if (request == null)
                return NotFound();

            if (request.Status != RequestStatus.Pending &&
                request.Status != RequestStatus.Approved)
            {
                TempData["Error"] = "لا يمكن رفض هذا الطلب.";
                return RedirectToAction(nameof(PharmacyRequests));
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
                TempData["Error"] = "تغيّرت حالة الطلب ولا يمكن إرجاع الكمية.";
                return RedirectToAction(nameof(PharmacyRequests));
            }
            await SolidarityFund.ReleaseAsync(_context, request.RequestId);


            await ReturnToStockAsync(request.ProductId, request.RequestedQuantity);

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم رفض طلبك",
                $"تم رفض طلبك للمنتج '{request.Product.ProductName}'. السبب: {cleanReason}",
                "/Request/MyRequests");

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            await _notificationService.DispatchQueuedAsync();

            TempData["Success"] = "تم رفض الطلب وإرجاع الكمية للمخزون وإرسال إشعار للمستفيد.";
            return RedirectToAction(nameof(PharmacyRequests));
        }

        private void PopulateProductDisplayFields(RequestViewModel model, Product product)
        {
            var originGov = !string.IsNullOrWhiteSpace(product.Pharmacy?.Governorate)
                ? product.Pharmacy!.Governorate
                : product.Governorate;

            var pickupAddress = product.Pharmacy != null
                ? $"{product.Pharmacy.Governorate} - {product.Pharmacy.City} - {product.Pharmacy.Address}"
                : (!string.IsNullOrWhiteSpace(product.SellerPickupAddress)
                    ? $"{product.Governorate} - {product.SellerPickupAddress}"
                    : product.Governorate);

            ViewBag.Product = product;
            ViewBag.PricingOptions = _pricingCalculator.Options;
            ViewBag.Governorates = EgyptianGovernorates.All;

            model.ProductId = product.ProductId;
            model.ProductName = product.ProductName;
            model.TargetAudience = product.TargetAudience;
            model.Category = product.Category;
            model.SubCategory = product.SubCategory;
            model.ListingFlow = product.ListingFlow;
            model.RequiresPrescription = MedicalCategories.RequiresPrescription(product.Category);
            model.OriginalPharmacyPrice = product.OriginalPharmacyPrice;
            model.SellerPrice = product.SellerPrice;
            model.PlatformFee = product.PlatformFee;
            model.FinalBeneficiaryPrice = product.FinalBeneficiaryPrice;
            model.HasPharmacy = product.PharmacyId.HasValue;
            model.PharmacyName = product.Pharmacy?.PharmacyName;
            model.OriginGovernorate = string.IsNullOrWhiteSpace(originGov) ? "القاهرة" : originGov;
            model.PickupAddress = pickupAddress;
            model.AvailableQuantity = product.Quantity;
        }

        private int GetCurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        }

        private async Task<Product?> GetAvailableProductAsync(int productId)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            return await _context.Products
                .AsNoTracking()
                .Include(p => p.Pharmacy)
                .FirstOrDefaultAsync(p =>
                    p.ProductId == productId &&
                    p.Status == ProductStatus.Approved &&
                    (p.ListingFlow == ListingFlows.DirectC2C || (p.Pharmacy != null && p.Pharmacy.IsVerified)) &&
                    p.Quantity > 0 &&
                    p.ExpiryDate >= today);
        }

        private async Task<List<int>> GetMyPharmacyIdsAsync()
        {
            var userId = GetCurrentUserId();

            return await _context.Pharmacies
                .Where(p => p.PharmacistId == userId)
                .Select(p => p.PharmacyId)
                .ToListAsync();
        }

        private async Task<Request?> GetMyPharmacyRequestAsync(int requestId)
        {
            if (User.IsInRole(Roles.Admin))
            {
                return await _context.Requests
                    .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                    .Include(r => r.Beneficiary)
                    .FirstOrDefaultAsync(r => r.RequestId == requestId);
            }

            var pharmacyIds = await GetMyPharmacyIdsAsync();

            return await _context.Requests
                .Include(r => r.Product)
                .ThenInclude(p => p.Pharmacy)
                .Include(r => r.Beneficiary)
                .FirstOrDefaultAsync(r =>
                    r.RequestId == requestId &&
                    r.Product.PharmacyId.HasValue &&
                    pharmacyIds.Contains(r.Product.PharmacyId.Value));
        }

        private async Task ReturnToStockAsync(int productId, int quantity)
        {
            await _context.Products
                .Where(p => p.ProductId == productId)
                .ExecuteUpdateAsync(update => update.SetProperty(
                    p => p.Quantity, p => p.Quantity + quantity));
        }
    }
}
