using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    [Authorize(Roles = Roles.Pharmacist + "," + Roles.Admin)]
    public class CollectionController : Controller
    {
        private readonly DawiContext _context;
        private readonly INotificationService _notificationService;

        public CollectionController(DawiContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // الأدمن يشوف الكل، والصيدلي يشوف طلبات صيدلياته بس
        private IQueryable<Request> ManageableRequests()
        {
            var query = _context.Requests
                .Include(r => r.AidRequests)
                .Include(r => r.Product).ThenInclude(p => p.Pharmacy)
                .Include(r => r.Beneficiary)
                .AsQueryable();

            if (User.IsInRole(Roles.Admin))
                return query;

            var userId = CurrentUserId;
            return query.Where(r => r.Product.Pharmacy != null
                                 && r.Product.Pharmacy.PharmacistId == userId);
        }

        private IActionResult Back(string error)
        {
            TempData["ErrorMessage"] = error;
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var requests = await ManageableRequests()
                .AsNoTracking()
                .Where(r => r.Status != RequestStatus.Cancelled && r.Status != RequestStatus.Rejected && r.RejectionReason == null && r.CollectedAt == null)
                .OrderBy(r => r.CollectionDate ?? DateTime.MaxValue)
                .ToListAsync();

            return View(requests);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var request = await ManageableRequests()
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.RequestId == id);

            if (request == null)
                return NotFound();

            return View(request);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Schedule(int id, DateTime collectionDate)
        {
            if (collectionDate <= TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Africa/Cairo"))
            {
                TempData["ErrorMessage"] = "يجب أن يكون موعد الاستلام في المستقبل.";
                return RedirectToAction(nameof(Details), new { id });
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var request = await ManageableRequests().FirstOrDefaultAsync(r => r.RequestId == id);
            if (request == null)
                return NotFound();

            if (request.Status == RequestStatus.Cancelled || request.Status == RequestStatus.Rejected || request.RejectionReason != null || request.CollectedAt != null)
                return Back("لا يمكن تعديل موعد الاستلام لهذا الطلب.");

            request.CollectionDate = collectionDate;
            request.Status = RequestStatus.Approved;

            var feeSummary = request.FeeAmount <= 0
                ? "مجاناً (0.00 ج.م)"
                : $"{request.FeeAmount:0.00} ج.م";
            var beneficiaryLink = (request.FeeAmount > 0 && !request.IsPaid)
                ? "/Payment"
                : "/Request/MyRequests";

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم تحديد موعد الاستلام والرسوم",
                $"تمت الموافقة وتحديد موعد استلام '{request.Product.ProductName}': {collectionDate:yyyy-MM-dd HH:mm} — الرسوم: {feeSummary}.",
                beneficiaryLink);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            await _notificationService.DispatchQueuedAsync();

            TempData["SuccessMessage"] = "تم تحديد موعد الاستلام والرسوم بنجاح.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirm(int id)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var request = await ManageableRequests()
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.RequestId == id);
            if (request == null)
                return NotFound();

            if (request.Status == RequestStatus.Cancelled || request.Status == RequestStatus.Rejected || request.RejectionReason != null || request.CollectedAt != null)
                return Back("لا يمكن تأكيد استلام هذا الطلب.");

            var isCashCollection = request.FeeAmount > 0
                && !request.IsPaid
                && request.PaymentStatus == PaymentStatuses.CashOnPickup
                && request.DeliveryMethod == DeliveryMethods.PharmacyPickup
                && request.Product.PharmacyId != null;

            if (request.FeeAmount > 0 && !request.IsPaid && !isCashCollection)
                return Back("لم يتم دفع الرسوم المطلوبة لهذا الطلب بعد.");

            var now = DateTime.UtcNow;
            int updated;

            if (isCashCollection)
            {
                updated = await _context.Requests
                    .Where(r => r.RequestId == id
                             && r.Status != RequestStatus.Cancelled
                             && r.Status != RequestStatus.Rejected
                             && r.RejectionReason == null
                             && r.CollectedAt == null
                             && !r.IsPaid
                             && r.FeeAmount > 0
                             && r.PaymentStatus == PaymentStatuses.CashOnPickup
                             && r.DeliveryMethod == DeliveryMethods.PharmacyPickup
                             && r.Product.PharmacyId != null)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.IsPaid, true)
                        .SetProperty(r => r.PaymentStatus, PaymentStatuses.Paid)
                        .SetProperty(r => r.PaymentProvider, PaymentProviders.CashOnPickup)
                        .SetProperty(r => r.PaidAt, now)
                        .SetProperty(r => r.CollectedAt, now)
                        .SetProperty(r => r.Status, RequestStatus.Collected));
            }
            else
            {
                updated = await _context.Requests
                    .Where(r => r.RequestId == id
                             && r.Status != RequestStatus.Cancelled
                             && r.Status != RequestStatus.Rejected
                             && r.RejectionReason == null
                             && r.CollectedAt == null
                             && (r.FeeAmount <= 0 || r.IsPaid))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.CollectedAt, now)
                        .SetProperty(r => r.Status, RequestStatus.Collected));
            }

            if (updated <= 0)
                return Back("تغيّرت حالة الطلب ولا يمكن تأكيد التسليم حالياً.");

            var beneficiaryMessage = isCashCollection
                ? $"تم تحصيل مبلغ {request.FeeAmount:0.00} ج.م نقداً وتسليم '{request.Product.ProductName}' إليك بنجاح. نتمنى لك دوام الصحة."
                : $"تم تسليم '{request.Product.ProductName}' إليك بنجاح. نتمنى لك دوام الصحة.";

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم تأكيد تسليم طلبك",
                beneficiaryMessage,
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

            TempData["SuccessMessage"] = isCashCollection
                ? "تم تحصيل المبلغ نقداً وتأكيد تسليم الدواء بنجاح."
                : "تم تأكيد تسليم الدواء بنجاح.";
            return RedirectToAction(nameof(Index));
        }
    }
}

