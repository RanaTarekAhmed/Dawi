using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    [Authorize(Roles = Roles.Beneficiary)]
    public class PaymentController : Controller
    {
        private readonly DawiContext _context;
        private readonly IPricingCalculator _pricingCalculator;
        private readonly INotificationService _notificationService;

        public PaymentController(
            DawiContext context,
            IPricingCalculator pricingCalculator,
            INotificationService notificationService)
        {
            _context = context;
            _pricingCalculator = pricingCalculator;
            _notificationService = notificationService;
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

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

            ViewBag.PricingOptions = _pricingCalculator.Options;
            ViewBag.Governorates = EgyptianGovernorates.All;
            return View(payments);
        }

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

            ViewBag.PricingOptions = _pricingCalculator.Options;
            return View(payment);
        }

        [HttpPost]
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

            if (request.IsPaid || request.Status == RequestStatus.Cancelled || request.Status == RequestStatus.Rejected || request.RejectionReason != null || request.CollectedAt != null || request.Status == RequestStatus.Cancelled)
            {
                TempData["ErrorMessage"] = "لا يمكن تعديل طريقة التوصيل لهذا الطلب.";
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
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pay(int id)
        {
            var userId = CurrentUserId;

            var updated = await _context.Requests
                .Where(r => r.RequestId == id
                         && r.BeneficiaryId == userId
                         && r.Status != RequestStatus.Cancelled && r.Status != RequestStatus.Rejected
                         && !r.IsPaid
                         && r.RejectionReason == null
                         && r.CollectedAt == null
                         && r.FeeAmount > 0
                         && (r.CollectionDate != null
                             || (r.Product.ListingFlow == ListingFlows.DirectC2C && r.Product.PharmacyId == null)))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.IsPaid, true));

            if (updated > 0)
            {
                var paidRequest = await _context.Requests
                    .AsNoTracking()
                    .Include(r => r.Product)
                        .ThenInclude(p => p.Pharmacy)
                    .FirstOrDefaultAsync(r => r.RequestId == id);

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

                TempData["SuccessMessage"] = "تم تسجيل الدفع بنجاح.";
                return RedirectToAction(nameof(Index));
            }

            var request = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (request == null)
                return NotFound();

            TempData["ErrorMessage"] = request switch
            {
                { RejectionReason: not null } => "لا يمكن الدفع للطلبات المرفوضة.",
                { IsPaid: true } => "تم دفع هذا الطلب مسبقاً ولا يمكن تكرار الدفع.",
                { CollectedAt: not null } => "تم استلام هذا الطلب بالفعل.",
                { FeeAmount: <= 0 } => "لا توجد رسوم مستحقة على هذا الطلب.",
                { CollectionDate: null } when !(request.Product.ListingFlow == ListingFlows.DirectC2C && request.Product.PharmacyId == null)
                    => "يجب أن يحدد الصيدلي موعد الاستلام قبل إتاحة الدفع.",
                _ => "تعذر تسجيل الدفع. يرجى المحاولة مرة أخرى."
            };

            return RedirectToAction(nameof(Index));
        }
    }
}
