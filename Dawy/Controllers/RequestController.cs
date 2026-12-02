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
        private readonly IPrescriptionReaderService _prescriptionReaderService;

        public RequestController(
            DawiContext context,
            IWebHostEnvironment environment,
            IPrescriptionReaderService prescriptionReaderService)
        {
            _context = context;
            _environment = environment;
            _prescriptionReaderService = prescriptionReaderService;
        }

        // GET: /Request/Create?productId=5
        [HttpGet]
        [Authorize(Roles = Roles.Beneficiary)]
        public async Task<IActionResult> Create(int productId)
        {
            var product = await GetAvailableProductAsync(productId);
            if (product == null)
                return NotFound();

            ViewBag.Product = product;

            return View(new RequestViewModel
            {
                ProductId = product.ProductId,
                ProductName = product.ProductName,
                TargetAudience = product.TargetAudience,
                Category = product.Category,
                SubCategory = product.SubCategory,
                ListingFlow = product.ListingFlow,
                RequiresPrescription = MedicalCategories.RequiresPrescription(product.Category),
                OriginalPharmacyPrice = product.OriginalPharmacyPrice,
                FinalBeneficiaryPrice = product.FinalBeneficiaryPrice,
                HasPharmacy = product.PharmacyId.HasValue,
                PharmacyName = product.Pharmacy?.PharmacyName,
                AvailableQuantity = product.Quantity,
                DeliveryMethod = product.PharmacyId.HasValue
                    ? DeliveryMethods.PharmacyPickup
                    : DeliveryMethods.HomeDelivery,
                Quantity = 1
            });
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

            ViewBag.Product = product;
            model.ProductName = product.ProductName;
            model.TargetAudience = product.TargetAudience;
            model.Category = product.Category;
            model.SubCategory = product.SubCategory;
            model.ListingFlow = product.ListingFlow;
            model.RequiresPrescription = MedicalCategories.RequiresPrescription(product.Category);
            model.OriginalPharmacyPrice = product.OriginalPharmacyPrice;
            model.FinalBeneficiaryPrice = product.FinalBeneficiaryPrice;
            model.HasPharmacy = product.PharmacyId.HasValue;
            model.PharmacyName = product.Pharmacy?.PharmacyName;
            model.AvailableQuantity = product.Quantity;

            if (model.RequiresPrescription &&
                model.PrescriptionImage == null &&
                string.IsNullOrWhiteSpace(model.PrescriptionImageUrl))
            {
                ModelState.AddModelError(
                    nameof(model.PrescriptionImage),
                    "صورة الروشتة مطلوبة للأدوية الطبية.");
            }

            if (!DeliveryMethods.IsValid(model.DeliveryMethod))
            {
                ModelState.AddModelError(nameof(model.DeliveryMethod), "يرجى اختيار طريقة الاستلام أو التوصيل.");
            }
            else if (!product.PharmacyId.HasValue && model.DeliveryMethod == DeliveryMethods.PharmacyPickup)
            {
                ModelState.AddModelError(nameof(model.DeliveryMethod),
                    "هذا المنتج متاح في المسار المباشر (C2C) بدون صيدلية، يرجى اختيار التوصيل للمنزل.");
            }

            if (model.DeliveryMethod == DeliveryMethods.HomeDelivery &&
                string.IsNullOrWhiteSpace(model.DeliveryAddress))
            {
                ModelState.AddModelError(nameof(model.DeliveryAddress),
                    "عنوان التوصيل مطلوب عند اختيار التوصيل للمنزل.");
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
                    return NotFound();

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

                // Future AI OCR hook invocation
                _ = await _prescriptionReaderService.ReadPrescriptionAsync(model.PrescriptionImageUrl);
            }

            var totalFee = Math.Round(product.FinalBeneficiaryPrice * model.Quantity, 2, MidpointRounding.AwayFromZero);
            var isDirectWithoutPharmacy = product.ListingFlow == ListingFlows.DirectC2C && !product.PharmacyId.HasValue;

            _context.Requests.Add(new Request
            {
                BeneficiaryId = userId,
                ProductId = model.ProductId,
                RequestedQuantity = model.Quantity,
                PrescriptionImageUrl = model.PrescriptionImageUrl,
                DeliveryMethod = model.DeliveryMethod,
                DeliveryAddress = model.DeliveryMethod == DeliveryMethods.HomeDelivery
                    ? model.DeliveryAddress?.Trim()
                    : null,
                RequestDate = DateTime.UtcNow,
                Status = isDirectWithoutPharmacy ? RequestStatus.Approved : RequestStatus.Pending,
                FeeAmount = totalFee,
                IsPaid = false
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            if (product.PharmacyId.HasValue)
            {
                var pharmacistId = await _context.Pharmacies
                    .Where(p => p.PharmacyId == product.PharmacyId.Value)
                    .Select(p => p.PharmacistId)
                    .FirstOrDefaultAsync();

                if (pharmacistId.HasValue)
                {
                    await NotificationService.NotifyUsersAsync(
                        _context,
                        new[] { pharmacistId.Value },
                        "طلب جديد على منتج في صيدليتك",
                        $"طلب المستفيد {model.Quantity} من '{product.ProductName}'. راجع الطلبات وحدد موعد الاستلام.",
                        "/Request/PharmacyRequests");
                }
            }

            await NotificationService.NotifyUsersAsync(
                _context,
                new[] { product.DonorId },
                "تم طلب عرضك",
                isDirectWithoutPharmacy
                    ? $"طلب أحد المستفيدين {model.Quantity} من '{product.ProductName}' للتوصيل المباشر."
                    : $"طلب أحد المستفيدين {model.Quantity} من تبرعك '{product.ProductName}'. سيُبلَّغ عند التسليم.",
                "/Donation");

            await _context.SaveChangesAsync();

            TempData["Success"] = isDirectWithoutPharmacy && totalFee > 0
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

            request.Status = RequestStatus.Cancelled;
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
            var request = await GetMyPharmacyRequestAsync(id);
            if (request == null)
                return NotFound();

            if (request.RejectionReason != null ||
                request.CollectedAt != null ||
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

            await NotificationService.NotifyUsersAsync(
                _context,
                new[] { request.Product.DonorId },
                "تم تسليم تبرعك",
                $"تم تسليم '{request.Product.ProductName}' إلى المستفيد بنجاح. شكراً لمساهمتك.",
                "/Donation");

            await _context.SaveChangesAsync();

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
            request.Status = RequestStatus.Rejected;
            request.RejectionReason = cleanReason;

            await ReturnToStockAsync(request.ProductId, request.RequestedQuantity);

            _context.Notifications.Add(new Notification
            {
                UserId = request.BeneficiaryId,
                Title = "تم رفض طلبك",
                Message = $"تم رفض طلبك للمنتج '{request.Product.ProductName}'. السبب: {cleanReason}",
                Link = "/Request/MyRequests",
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = "تم رفض الطلب وإرجاع الكمية للمخزون وإرسال إشعار للمستفيد.";
            return RedirectToAction(nameof(PharmacyRequests));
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
