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

        public PaymentController(DawiContext context)
        {
            _context = context;
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        public async Task<IActionResult> Index()
        {
            var userId = CurrentUserId;

            var payments = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .Where(r => r.BeneficiaryId == userId && r.FeeAmount > 0)
                .OrderByDescending(r => r.RequestDate)
                .ToListAsync();

            return View(payments);
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var userId = CurrentUserId;

            var payment = await _context.Requests
                .AsNoTracking()
                .Include(r => r.Product)
                    .ThenInclude(p => p.Pharmacy)
                .FirstOrDefaultAsync(r => r.RequestId == id && r.BeneficiaryId == userId);

            if (payment == null)
                return NotFound();

            return View(payment);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pay(int id)
        {
            var userId = CurrentUserId;

            var updated = await _context.Requests
                .Where(r => r.RequestId == id
                         && r.BeneficiaryId == userId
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
                    .FirstOrDefaultAsync(r => r.RequestId == id);

                if (paidRequest != null)
                {
                    await NotificationService.NotifyUsersAsync(
                        _context,
                        new[] { paidRequest.Product.DonorId },
                        "تم سداد قيمة الطلب",
                        $"سُجِّل سداد قيمة '{paidRequest.Product.ProductName}' ({paidRequest.FeeAmount:0.00} ج.م) من المستفيد.",
                        "/Donation");
                    await _context.SaveChangesAsync();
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
