using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;

namespace Dawi.Controllers
{
    [Authorize]
    public class PaymentController : Controller
    {
        private const long MaxReceiptSizeBytes = 5 * 1024 * 1024;
        private static readonly HashSet<string> AllowedReceiptExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        private readonly DawiContext _context;
        private readonly IPricingCalculator _pricingCalculator;
        private readonly INotificationService _notificationService;
        private readonly IPaymentService _paymentService;
        private readonly EgyptianWalletOptions _walletOptions;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<PaymentController> _logger;

        public PaymentController(
            DawiContext context,
            IPricingCalculator pricingCalculator,
            INotificationService notificationService,
            IPaymentService paymentService,
            IOptions<EgyptianWalletOptions> walletOptions,
            IWebHostEnvironment environment,
            ILogger<PaymentController> logger)
        {
            _context = context;
            _pricingCalculator = pricingCalculator;
            _notificationService = notificationService;
            _paymentService = paymentService;
            _walletOptions = walletOptions.Value;
            _environment = environment;
            _logger = logger;
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        [HttpGet]
        [Authorize(Roles = Roles.Beneficiary)]
        public async Task<IActionResult> Index()
        {
            var userId = CurrentUserId;

            var payments = await _context.Requests
                .AsNoTracking()
                .Include(r => r.AidRequests)
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .Where(r => r.BeneficiaryId == userId)
                .OrderByDescending(r => r.RequestDate)
                .ToListAsync();

            PopulatePaymentViewBag();
            ViewBag.Governorates = EgyptianGovernorates.All;
            return View(payments);
        }

        [HttpGet]
        [Authorize(Roles = Roles.Beneficiary)]
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var userId = CurrentUserId;

            var payment = await _context.Requests
                .AsNoTracking()
                .Include(r => r.AidRequests)
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (payment == null)
                return NotFound();

            PopulatePaymentViewBag();
            return View(payment);
        }

        [HttpPost]
        [Authorize(Roles = Roles.Beneficiary)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateDelivery(
            int id,
            string deliveryMethod,
            string? governorate,
            string? deliveryAddress)
        {
            var userId = CurrentUserId;

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var request = await _context.Requests
                .Include(r => r.AidRequests)
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (request == null)
                return NotFound();

            if (request.IsPaid
                || request.Status == RequestStatus.Cancelled
                || request.Status == RequestStatus.Rejected
                || request.RejectionReason != null
                || request.CollectedAt != null)
            {
                TempData["ErrorMessage"] = "لا يمكن تعديل طريقة التوصيل لهذا الطلب.";
                return RedirectToAction(nameof(Index));
            }

            if (request.PaymentStatus == PaymentStatuses.PendingVerification)
            {
                TempData["ErrorMessage"] = "لا يمكن تعديل طريقة التوصيل أثناء مراجعة إيصال التحويل من الإدارة.";
                return RedirectToAction(nameof(Index));
            }

            if (!DeliveryMethods.IsValid(deliveryMethod))
            {
                TempData["ErrorMessage"] = "طريقة التوصيل المختارة غير صالحة.";
                return RedirectToAction(nameof(Index));
            }

            var normalizedMethod = deliveryMethod;
            if (!request.Product.PharmacyId.HasValue && normalizedMethod == DeliveryMethods.PharmacyPickup)
                normalizedMethod = DeliveryMethods.SelfPickup;
            else if (request.Product.PharmacyId.HasValue && normalizedMethod == DeliveryMethods.SelfPickup)
                normalizedMethod = DeliveryMethods.PharmacyPickup;

            if (normalizedMethod == DeliveryMethods.HomeDelivery && !EgyptianGovernorates.IsValid(governorate))
            {
                TempData["ErrorMessage"] = "يرجى اختيار المحافظة عند طلب التوصيل للمنزل.";
                return RedirectToAction(nameof(Index));
            }

            var resolvedAddress = string.IsNullOrWhiteSpace(deliveryAddress)
                ? request.DeliveryAddress
                : deliveryAddress.Trim();

            if (normalizedMethod == DeliveryMethods.HomeDelivery && string.IsNullOrWhiteSpace(resolvedAddress))
            {
                TempData["ErrorMessage"] = "يرجى إدخال عنوان التوصيل عند اختيار التوصيل للمنزل.";
                return RedirectToAction(nameof(Index));
            }

            var orderPricing = _pricingCalculator.CalculateOrderTotal(
                request.Product,
                request.RequestedQuantity,
                normalizedMethod,
                governorate);

            request.DeliveryMethod = orderPricing.DeliveryMethod;
            request.Governorate = orderPricing.DestinationGovernorate;
            request.DeliveryAddress = orderPricing.DeliveryMethod == DeliveryMethods.HomeDelivery
                ? resolvedAddress
                : null;

            if (orderPricing.DeliveryMethod != DeliveryMethods.PharmacyPickup
                && request.PaymentStatus == PaymentStatuses.CashOnPickup)
            {
                request.PaymentStatus = PaymentStatuses.Unpaid;
                request.PaymentProvider = null;
            }

            request.ShippingFee = orderPricing.ShippingFee;
            var aid = request.AidRequests.SingleOrDefault(a => a.Status == AidStatuses.Approved);
            if (aid != null)
            {
                var subsidy = Math.Round(orderPricing.TotalFee * aid.DiscountPercent / 100m, 2, MidpointRounding.AwayFromZero);
                if (!await SolidarityFund.CanAllocateAsync(_context, subsidy - aid.SubsidyAmount))
                {
                    TempData["ErrorMessage"] = "لا يغطي رصيد الصندوق زيادة الدعم المطلوبة لهذه الطريقة.";
                    return RedirectToAction(nameof(Index));
                }
                aid.SubsidyAmount = subsidy;
            }
            request.FeeAmount = orderPricing.TotalFee - (aid?.SubsidyAmount ?? 0);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["SuccessMessage"] = $"تم تحديث طريقة التوصيل لـ '{request.Product.ProductName}' — الإجمالي المحدث: {request.FeeAmount:0.00} ج.م.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [Authorize(Roles = Roles.Beneficiary)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pay(int id)
        {
            var userId = CurrentUserId;

            var request = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (request == null)
                return NotFound();

            var ineligibilityError = GetPayIneligibilityMessage(request);
            if (ineligibilityError != null)
            {
                TempData["ErrorMessage"] = ineligibilityError;
                return RedirectToAction(nameof(Index));
            }

            if (!_paymentService.IsStripeConfigured)
            {
                var completed = await CompletePaymentAsync(id, PaymentProviders.Simulated);
                if (completed)
                {
                    TempData["SuccessMessage"] = "تم تسجيل الدفع بنجاح (وضع المحاكاة المحلي).";
                }
                else
                {
                    TempData["ErrorMessage"] = "تعذر تسجيل الدفع. ربما تغيرت حالة الطلب.";
                }

                return RedirectToAction(nameof(Index));
            }

            try
            {
                var baseSuccessUrl = Url.Action(nameof(StripeSuccess), "Payment", new { id }, Request.Scheme, Request.Host.Value)!;
                var separator = baseSuccessUrl.Contains('?') ? "&" : "?";
                var successUrl = $"{baseSuccessUrl}{separator}session_id={{CHECKOUT_SESSION_ID}}";
                var cancelUrl = Url.Action(nameof(StripeCancel), "Payment", new { id }, Request.Scheme, Request.Host.Value)!;

                var (sessionId, checkoutUrl) = await _paymentService.CreateStripeCheckoutSessionAsync(
                    request,
                    userId,
                    successUrl,
                    cancelUrl,
                    HttpContext.RequestAborted);

                await _context.Requests
                    .Where(r => r.RequestId == id
                             && r.BeneficiaryId == userId
                             && !r.IsPaid
                             && r.Status != RequestStatus.Cancelled
                             && r.Status != RequestStatus.Rejected
                             && r.RejectionReason == null
                             && r.CollectedAt == null
                             && r.PaymentStatus != PaymentStatuses.PendingVerification)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.StripeSessionId, sessionId));

                return Redirect(checkoutUrl);
            }
            catch (StripeException ex)
            {
                _logger.LogError(ex, "Stripe Checkout session creation failed for RequestId {RequestId}", id);
                TempData["ErrorMessage"] = "تعذر الاتصال ببوابة الدفع الإلكتروني حالياً. يرجى المحاولة مرة أخرى أو اختيار وسيلة دفع أخرى.";
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpGet]
        [Authorize(Roles = Roles.Beneficiary)]
        public async Task<IActionResult> StripeSuccess(int id, [FromQuery(Name = "session_id")] string? sessionId)
        {
            var userId = CurrentUserId;

            var requestExists = await _context.Requests
                .AsNoTracking()
                .AnyAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (!requestExists)
                return NotFound();

            if (string.IsNullOrWhiteSpace(sessionId) || !_paymentService.IsStripeConfigured)
            {
                TempData["ErrorMessage"] = "بيانات جلسة الدفع غير مكتملة أو غير مفعّلة.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                var (isPaid, paymentIntentId, verifiedRequestId) = await _paymentService.VerifyStripeSessionAsync(
                    sessionId,
                    HttpContext.RequestAborted);

                if (!isPaid || verifiedRequestId != id)
                {
                    TempData["ErrorMessage"] = "لم يتم تأكيد الدفع من بوابة Stripe بعد.";
                    return RedirectToAction(nameof(Index));
                }

                var completed = await CompletePaymentAsync(id, PaymentProviders.Stripe, sessionId, paymentIntentId);
                if (completed || await _context.Requests.AsNoTracking().AnyAsync(r => r.RequestId == id && r.IsPaid))
                {
                    TempData["SuccessMessage"] = "تم الدفع بنجاح عبر البطاقة البنكية وتأكيد الطلب.";
                }
                else
                {
                    TempData["ErrorMessage"] = "تعذر إتمام تحديث حالة الدفع للطلب.";
                }
            }
            catch (StripeException ex)
            {
                _logger.LogError(ex, "Stripe session verification failed for RequestId {RequestId}", id);
                TempData["ErrorMessage"] = "حدث خطأ أثناء التحقق من عملية الدفع لدى Stripe.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Roles = Roles.Beneficiary)]
        public IActionResult StripeCancel(int id)
        {
            TempData["ErrorMessage"] = "تم إلغاء عملية الدفع. لم يتم خصم أي مبلغ، يمكنك المحاولة مرة أخرى.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost("/api/payment/webhook")]
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> StripeWebhook()
        {
            if (!_paymentService.IsStripeConfigured)
                return BadRequest();

            var signature = Request.Headers["Stripe-Signature"].ToString();
            if (string.IsNullOrWhiteSpace(signature))
                return BadRequest();

            string payload;
            using (var reader = new StreamReader(Request.Body))
            {
                payload = await reader.ReadToEndAsync();
            }

            Event stripeEvent;
            try
            {
                stripeEvent = _paymentService.ConstructWebhookEvent(payload, signature);
            }
            catch (Exception ex) when (ex is StripeException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Invalid Stripe webhook signature or payload.");
                return BadRequest();
            }

            if (stripeEvent.Type == EventTypes.CheckoutSessionCompleted
                && stripeEvent.Data.Object is Stripe.Checkout.Session session
                && string.Equals(session.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase))
            {
                string? rawRequestId = null;
                session.Metadata?.TryGetValue("requestId", out rawRequestId);
                rawRequestId ??= session.ClientReferenceId;

                if (int.TryParse(rawRequestId, out var requestId))
                {
                    await CompletePaymentAsync(requestId, PaymentProviders.Stripe, session.Id, session.PaymentIntentId);
                }
            }

            return Ok();
        }

        [HttpPost]
        [Authorize(Roles = Roles.Beneficiary)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitWalletTransfer(
            int id,
            string provider,
            string senderAccount,
            string transferReference,
            IFormFile? receiptFile)
        {
            var userId = CurrentUserId;

            if (provider != PaymentProviders.VodafoneCash && provider != PaymentProviders.InstaPay)
            {
                TempData["ErrorMessage"] = "وسيلة التحويل المختارة غير صالحة.";
                return RedirectToAction(nameof(Index));
            }

            var cleanSender = senderAccount?.Trim();
            var cleanReference = transferReference?.Trim();

            if (string.IsNullOrWhiteSpace(cleanSender) || cleanSender.Length > 120)
            {
                TempData["ErrorMessage"] = "يرجى إدخال رقم المحفظة أو حساب InstaPay المحول منه بشكل صحيح.";
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(cleanReference) || cleanReference.Length > 100)
            {
                TempData["ErrorMessage"] = "يرجى إدخال الرقم المرجعي لعملية التحويل.";
                return RedirectToAction(nameof(Index));
            }

            if (receiptFile == null || receiptFile.Length == 0)
            {
                TempData["ErrorMessage"] = "يرجى إرفاق صورة إيصال التحويل.";
                return RedirectToAction(nameof(Index));
            }

            if (receiptFile.Length > MaxReceiptSizeBytes)
            {
                TempData["ErrorMessage"] = "حجم صورة الإيصال يجب ألا يتجاوز 5 ميجابايت.";
                return RedirectToAction(nameof(Index));
            }

            var extension = Path.GetExtension(receiptFile.FileName).ToLowerInvariant();
            if (!AllowedReceiptExtensions.Contains(extension) || !await IsValidReceiptImageAsync(receiptFile, extension))
            {
                TempData["ErrorMessage"] = "ملف الإيصال غير صالح. يُسمح فقط بالصور الحقيقية بصيغ JPG أو PNG أو WebP.";
                return RedirectToAction(nameof(Index));
            }

            var request = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (request == null)
                return NotFound();

            var ineligibilityError = GetPayIneligibilityMessage(request);
            if (ineligibilityError != null)
            {
                TempData["ErrorMessage"] = ineligibilityError;
                return RedirectToAction(nameof(Index));
            }

            var receiptsFolder = Path.Combine(_environment.ContentRootPath, "App_Data", "payment-receipts");
            Directory.CreateDirectory(receiptsFolder);

            var fileName = $"{Guid.NewGuid():N}{extension}";
            var fullPath = Path.Combine(receiptsFolder, fileName);

            try
            {
                await using (var stream = new FileStream(fullPath, FileMode.CreateNew))
                {
                    await receiptFile.CopyToAsync(stream);
                }
            }
            catch
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);
                throw;
            }

            var updated = await _context.Requests
                .Where(r => r.RequestId == id
                         && r.BeneficiaryId == userId
                         && !r.IsPaid
                         && r.Status != RequestStatus.Cancelled
                         && r.Status != RequestStatus.Rejected
                         && r.RejectionReason == null
                         && r.CollectedAt == null
                         && r.FeeAmount > 0
                         && r.PaymentStatus != PaymentStatuses.PendingVerification
                         && (r.CollectionDate != null
                             || (r.Product.ListingFlow == ListingFlows.DirectC2C && r.Product.PharmacyId == null)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.PaymentStatus, PaymentStatuses.PendingVerification)
                    .SetProperty(r => r.PaymentProvider, provider)
                    .SetProperty(r => r.SenderPaymentAccount, cleanSender)
                    .SetProperty(r => r.TransferReference, cleanReference)
                    .SetProperty(r => r.TransferReceiptPath, fileName)
                    .SetProperty(r => r.PaymentRejectionReason, (string?)null));

            if (updated <= 0)
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);

                TempData["ErrorMessage"] = "تعذر إرسال بيانات التحويل نظراً لتغير حالة الطلب.";
                return RedirectToAction(nameof(Index));
            }

            if (!string.IsNullOrWhiteSpace(request.TransferReceiptPath))
            {
                var oldPath = Path.Combine(receiptsFolder, Path.GetFileName(request.TransferReceiptPath));
                if (!string.Equals(oldPath, fullPath, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(oldPath))
                {
                    try { System.IO.File.Delete(oldPath); }
                    catch (IOException) { }
                }
            }

            await _notificationService.NotifyRoleAsync(
                Roles.Admin,
                "تحويل مالي بانتظار المراجعة",
                $"أرسل المستفيد إيصال تحويل ({PaymentProviders.GetLabel(provider)}) للطلب #{id} لـ '{request.Product.ProductName}' بقيمة {request.FeeAmount:0.00} ج.م.",
                "/Admin/Finance#pending-transfers");

            TempData["SuccessMessage"] = "تم إرسال بيانات التحويل والإيصال بنجاح. سيقوم الأدمن بمراجعته وتأكيد الدفع قريباً.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [Authorize(Roles = Roles.Beneficiary)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SelectCashOnPickup(int id)
        {
            var userId = CurrentUserId;

            var request = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (request == null)
                return NotFound();

            if (!request.Product.PharmacyId.HasValue || request.DeliveryMethod != DeliveryMethods.PharmacyPickup)
            {
                TempData["ErrorMessage"] = "الدفع عند الاستلام متاح فقط عند الاستلام من الصيدلية.";
                return RedirectToAction(nameof(Index));
            }

            if (request.PaymentStatus == PaymentStatuses.CashOnPickup && !request.IsPaid)
            {
                TempData["SuccessMessage"] = "تم اختيار الدفع نقداً عند الاستلام من الصيدلية مسبقاً لهذا الطلب.";
                return RedirectToAction(nameof(Index));
            }

            var ineligibilityError = GetPayIneligibilityMessage(request);
            if (ineligibilityError != null)
            {
                TempData["ErrorMessage"] = ineligibilityError;
                return RedirectToAction(nameof(Index));
            }

            var updated = await _context.Requests
                .Where(r => r.RequestId == id
                         && r.BeneficiaryId == userId
                         && !r.IsPaid
                         && r.Status != RequestStatus.Cancelled
                         && r.Status != RequestStatus.Rejected
                         && r.RejectionReason == null
                         && r.CollectedAt == null
                         && r.FeeAmount > 0
                         && r.CollectionDate != null
                         && r.Product.PharmacyId != null
                         && r.DeliveryMethod == DeliveryMethods.PharmacyPickup
                         && r.PaymentStatus != PaymentStatuses.PendingVerification
                         && r.PaymentStatus != PaymentStatuses.CashOnPickup)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.PaymentStatus, PaymentStatuses.CashOnPickup)
                    .SetProperty(r => r.PaymentProvider, PaymentProviders.CashOnPickup)
                    .SetProperty(r => r.PaymentRejectionReason, (string?)null));

            if (updated <= 0)
            {
                TempData["ErrorMessage"] = "تعذر اختيار الدفع عند الاستلام. يرجى التحقق من حالة الطلب.";
                return RedirectToAction(nameof(Index));
            }

            if (request.Product.Pharmacy?.PharmacistId is int pharmacistId)
            {
                await _notificationService.NotifyUsersAsync(
                    new[] { pharmacistId },
                    "اختيار الدفع نقداً عند الاستلام",
                    $"اختار المستفيد الدفع نقداً عند الاستلام من الصيدلية لـ '{request.Product.ProductName}' ({request.FeeAmount:0.00} ج.م). يرجى تحصيل المبلغ عند التسليم.",
                    $"/Collection/Details/{id}");
            }

            TempData["SuccessMessage"] = "تم اختيار الدفع نقداً عند الاستلام من الصيدلية. يرجى سداد المبلغ للصيدلي عند استلام الدواء.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Roles = $"{Roles.Beneficiary},{Roles.Admin}")]
        public async Task<IActionResult> Receipt(int id)
        {
            var request = await _context.Requests
                .AsNoTracking()
                .Select(r => new { r.RequestId, r.BeneficiaryId, r.TransferReceiptPath })
                .FirstOrDefaultAsync(r => r.RequestId == id);

            if (request == null || string.IsNullOrWhiteSpace(request.TransferReceiptPath))
                return NotFound();

            if (!User.IsInRole(Roles.Admin) && request.BeneficiaryId != CurrentUserId)
                return Forbid();

            var receiptsRoot = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, "App_Data", "payment-receipts"));
            var safeFileName = Path.GetFileName(request.TransferReceiptPath);
            var fullPath = Path.GetFullPath(Path.Combine(receiptsRoot, safeFileName));

            if (!fullPath.StartsWith(receiptsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || !System.IO.File.Exists(fullPath))
            {
                return NotFound();
            }

            var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "application/octet-stream"
            };

            Response.Headers.CacheControl = "no-store";
            Response.Headers.XContentTypeOptions = "nosniff";
            return PhysicalFile(fullPath, contentType);
        }

        private async Task<bool> CompletePaymentAsync(
            int requestId,
            string provider,
            string? sessionId = null,
            string? paymentIntentId = null)
        {
            var now = DateTime.UtcNow;

            var updated = await _context.Requests
                .Where(r => r.RequestId == requestId
                         && !r.IsPaid
                         && r.Status != RequestStatus.Cancelled
                         && r.Status != RequestStatus.Rejected
                         && r.RejectionReason == null
                         && r.CollectedAt == null
                         && r.FeeAmount > 0
                         && (r.CollectionDate != null
                             || (r.Product.ListingFlow == ListingFlows.DirectC2C && r.Product.PharmacyId == null)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.IsPaid, true)
                    .SetProperty(r => r.PaymentStatus, PaymentStatuses.Paid)
                    .SetProperty(r => r.PaymentProvider, provider)
                    .SetProperty(r => r.PaidAt, now)
                    .SetProperty(r => r.PaymentRejectionReason, (string?)null)
                    .SetProperty(r => r.StripeSessionId, r => sessionId ?? r.StripeSessionId)
                    .SetProperty(r => r.StripePaymentIntentId, r => paymentIntentId ?? r.StripePaymentIntentId));

            if (updated <= 0)
                return false;

            var paidRequest = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .FirstOrDefaultAsync(r => r.RequestId == requestId);

            if (paidRequest != null)
            {
                if (paidRequest.Product.PharmacyId.HasValue && paidRequest.Product.Pharmacy?.PharmacistId is int pharmacistId)
                {
                    await _notificationService.NotifyUsersAsync(
                        new[] { pharmacistId },
                        "تم سداد رسوم الطلب",
                        $"سُجِّل سداد قيمة '{paidRequest.Product.ProductName}' ({paidRequest.FeeAmount:0.00} ج.م) من المستفيد. الطلب جاهز لتأكيد التسليم.",
                        $"/Collection/Details/{paidRequest.RequestId}");
                }
                else
                {
                    await _notificationService.NotifyUsersAsync(
                        new[] { paidRequest.Product.DonorId },
                        "تم سداد قيمة الطلب المباشر",
                        $"سُجِّل سداد قيمة '{paidRequest.Product.ProductName}' ({paidRequest.FeeAmount:0.00} ج.م) من المستفيد. يمكنك الآن تأكيد التسليم.",
                        $"/Donation/Details/{paidRequest.ProductId}");
                }
            }

            return true;
        }

        private void PopulatePaymentViewBag()
        {
            ViewBag.PricingOptions = _pricingCalculator.Options;
            ViewBag.StripeEnabled = _paymentService.IsStripeConfigured;
            ViewBag.StripeTestMode = _paymentService.IsStripeTestMode;
            ViewBag.WalletOptions = _walletOptions;
        }

        private static string? GetPayIneligibilityMessage(Request request) => request switch
        {
            { Status: RequestStatus.Cancelled } => "لا يمكن الدفع لطلب ملغى.",
            { Status: RequestStatus.Rejected } or { RejectionReason: not null } => "لا يمكن الدفع للطلبات المرفوضة.",
            { IsPaid: true } => "تم دفع هذا الطلب مسبقاً ولا يمكن تكرار الدفع.",
            { CollectedAt: not null } => "تم استلام هذا الطلب بالفعل.",
            { PaymentStatus: PaymentStatuses.PendingVerification } => "هناك إيصال تحويل قيد المراجعة الإدارية حالياً لهذا الطلب.",
            { FeeAmount: <= 0 } => "لا توجد رسوم مستحقة على هذا الطلب.",
            { CollectionDate: null } when !(request.Product.ListingFlow == ListingFlows.DirectC2C && !request.Product.PharmacyId.HasValue)
                => "يجب أن يحدد الصيدلي موعد الاستلام قبل إتاحة الدفع.",
            _ => null
        };

        private static async Task<bool> IsValidReceiptImageAsync(IFormFile file, string extension)
        {
            var header = new byte[12];
            var totalRead = 0;

            await using var stream = file.OpenReadStream();
            while (totalRead < header.Length)
            {
                var read = await stream.ReadAsync(header.AsMemory(totalRead, header.Length - totalRead));
                if (read == 0)
                    break;
                totalRead += read;
            }

            return extension switch
            {
                ".jpg" or ".jpeg" => totalRead >= 3
                    && header[0] == 0xFF
                    && header[1] == 0xD8
                    && header[2] == 0xFF,

                ".png" => totalRead >= 8
                    && header[0] == 0x89
                    && header[1] == 0x50
                    && header[2] == 0x4E
                    && header[3] == 0x47
                    && header[4] == 0x0D
                    && header[5] == 0x0A
                    && header[6] == 0x1A
                    && header[7] == 0x0A,

                ".webp" => totalRead >= 12
                    && header[0] == (byte)'R'
                    && header[1] == (byte)'I'
                    && header[2] == (byte)'F'
                    && header[3] == (byte)'F'
                    && header[8] == (byte)'W'
                    && header[9] == (byte)'E'
                    && header[10] == (byte)'B'
                    && header[11] == (byte)'P',

                _ => false
            };
        }
    }
}
