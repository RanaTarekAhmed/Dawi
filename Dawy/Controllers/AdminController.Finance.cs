using Dawi.Models;
using Dawi.ViewModels;
using Dawi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers;

public partial class AdminController
{
    private async Task<FinanceSummary> FinanceSummaryAsync()
    {
        var active = _context.Requests.Where(r => r.Status != RequestStatus.Cancelled && r.Status != RequestStatus.Rejected);
        var summary = await active.Where(r => r.IsPaid).GroupBy(r => 1).Select(g => new FinanceSummary {
            Sales = g.Sum(r => r.FeeAmount), Paid = g.Count(), Shipping = g.Sum(r => r.ShippingFee),
            Platform = g.Sum(r => r.Product.PlatformFee * r.RequestedQuantity),
            Sellers = g.Sum(r => r.Product.SellerPrice * r.RequestedQuantity),
            Pharmacy = g.Sum(r => r.Product.ListingFlow == ListingFlows.PharmacyMediated
                ? r.Product.PharmacyCommission * r.RequestedQuantity : 0)
        }).SingleOrDefaultAsync() ?? new FinanceSummary();
        summary.Unpaid = await active.CountAsync(r => !r.IsPaid && r.FeeAmount > 0 && r.CollectedAt == null);
        summary.Subsidies = await SolidarityFund.SubsidiesAsync(_context);
        return summary;
    }

    [HttpGet]
    public async Task<IActionResult> Finance(string? status, DateTime? fromDate, DateTime? toDate)
    {
        ViewBag.Finance = await FinanceSummaryAsync();
        ViewBag.PendingTransfers = await _context.Requests
            .AsNoTracking()
            .Include(r => r.Beneficiary)
            .Include(r => r.Product)
                .ThenInclude(p => p.Pharmacy)
            .Where(r => r.PaymentStatus == PaymentStatuses.PendingVerification
                     && !r.IsPaid
                     && r.Status != RequestStatus.Cancelled
                     && r.Status != RequestStatus.Rejected)
            .OrderBy(r => r.RequestDate)
            .ThenBy(r => r.RequestId)
            .ToListAsync();

        ViewBag.Status = status;
        ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
        ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
        var query = _context.Requests.AsNoTracking().Include(r => r.Product).AsQueryable();
        if (fromDate.HasValue) query = query.Where(r => r.RequestDate >= fromDate.Value.Date);
        if (toDate.HasValue && toDate.Value.Date < DateTime.MaxValue.Date)
        {
            var end = toDate.Value.Date.AddDays(1);
            query = query.Where(r => r.RequestDate < end);
        }
        query = status switch {
            "Paid" => query.Where(r => r.IsPaid),
            "Unpaid" => query.Where(r => !r.IsPaid && r.FeeAmount > 0 && r.Status != RequestStatus.Cancelled && r.Status != RequestStatus.Rejected),
            "Free" => query.Where(r => r.FeeAmount == 0),
            _ => query
        };
        return View(await query.OrderByDescending(r => r.RequestDate).ThenByDescending(r => r.RequestId).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveWalletPayment(int id)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var now = DateTime.UtcNow;
        var updated = await _context.Requests
            .Where(r => r.RequestId == id
                     && !r.IsPaid
                     && r.PaymentStatus == PaymentStatuses.PendingVerification
                     && r.Status != RequestStatus.Cancelled
                     && r.Status != RequestStatus.Rejected
                     && r.RejectionReason == null
                     && r.CollectedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.IsPaid, true)
                .SetProperty(r => r.PaymentStatus, PaymentStatuses.Paid)
                .SetProperty(r => r.PaidAt, now)
                .SetProperty(r => r.PaymentRejectionReason, (string?)null));

        if (updated <= 0)
        {
            TempData["Error"] = "تعذر اعتماد التحويل؛ ربما تمت معالجته بالفعل أو تغيرت حالة الطلب.";
            return Redirect($"{Url.Action(nameof(Finance))}#pending-transfers");
        }

        var request = await _context.Requests
            .AsNoTracking()
            .Include(r => r.Product)
                .ThenInclude(p => p.Pharmacy)
            .FirstOrDefaultAsync(r => r.RequestId == id);

        if (request != null)
        {
            var providerLabel = PaymentProviders.GetLabel(request.PaymentProvider);
            await WriteAuditAsync(
                "WalletPaymentApproved",
                nameof(Request),
                id,
                $"{request.PaymentProvider} | Ref={request.TransferReference}");

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم اعتماد الدفع بنجاح",
                $"تمت مراجعة واعتماد تحويلك ({providerLabel}) للطلب #{id} لـ '{request.Product.ProductName}' بمبلغ {request.FeeAmount:0.00} ج.م.",
                $"/Payment/Details/{id}");

            if (request.Product.PharmacyId.HasValue && request.Product.Pharmacy?.PharmacistId is int pharmacistId)
            {
                await _notificationService.QueueUsersAsync(
                    new[] { pharmacistId },
                    "تم سداد رسوم الطلب",
                    $"اعتمدت الإدارة سداد '{request.Product.ProductName}' ({request.FeeAmount:0.00} ج.م) عبر {providerLabel}. الطلب جاهز لتأكيد التسليم.",
                    $"/Collection/Details/{id}");
            }
            else
            {
                await _notificationService.QueueUsersAsync(
                    new[] { request.Product.DonorId },
                    "تم سداد قيمة الطلب المباشر",
                    $"اعتمدت الإدارة سداد '{request.Product.ProductName}' ({request.FeeAmount:0.00} ج.م) عبر {providerLabel}. يمكنك الآن تأكيد التسليم.",
                    $"/Donation/Details/{request.ProductId}");
            }
        }

        await _context.SaveChangesAsync();
        await tx.CommitAsync();
        await _notificationService.DispatchQueuedAsync();

        TempData["Success"] = "تم اعتماد التحويل المالي وتحديث حالة الطلب بنجاح.";
        return Redirect($"{Url.Action(nameof(Finance))}#pending-transfers");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectWalletPayment(int id, string? reason)
    {
        var cleanReason = string.IsNullOrWhiteSpace(reason)
            ? "بيانات أو صورة إيصال التحويل غير مطابقة."
            : reason.Trim();
        if (cleanReason.Length > 300)
            cleanReason = cleanReason[..300];

        await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var updated = await _context.Requests
            .Where(r => r.RequestId == id
                     && !r.IsPaid
                     && r.PaymentStatus == PaymentStatuses.PendingVerification
                     && r.Status != RequestStatus.Cancelled
                     && r.Status != RequestStatus.Rejected)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.PaymentStatus, PaymentStatuses.Unpaid)
                .SetProperty(r => r.PaymentRejectionReason, cleanReason));

        if (updated <= 0)
        {
            TempData["Error"] = "تعذر رفض التحويل؛ ربما تمت معالجته بالفعل أو تغيرت حالة الطلب.";
            return Redirect($"{Url.Action(nameof(Finance))}#pending-transfers");
        }

        var request = await _context.Requests
            .AsNoTracking()
            .Include(r => r.Product)
            .FirstOrDefaultAsync(r => r.RequestId == id);

        if (request != null)
        {
            await WriteAuditAsync("WalletPaymentRejected", nameof(Request), id, cleanReason);

            await _notificationService.QueueUsersAsync(
                new[] { request.BeneficiaryId },
                "تم رفض إيصال التحويل المالي",
                $"تم رفض إيصال التحويل للطلب #{id} ({request.Product.ProductName}). السبب: {cleanReason}",
                $"/Payment/Details/{id}");
        }

        await _context.SaveChangesAsync();
        await tx.CommitAsync();
        await _notificationService.DispatchQueuedAsync();

        TempData["Success"] = "تم رفض التحويل وإرسال السبب إلى المستفيد.";
        return Redirect($"{Url.Action(nameof(Finance))}#pending-transfers");
    }

    [HttpGet]
    public async Task<IActionResult> AidRequests()
    {
        ViewBag.Finance = await FinanceSummaryAsync();
        return View(await _context.AidRequests.AsNoTracking().OrderByDescending(a => a.CreatedAt).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> AidPrescription(int id, [FromServices] IWebHostEnvironment environment)
    {
        var url = await _context.AidRequests.Where(a => a.AidRequestId == id).Select(a => a.PrescriptionUrl).FirstOrDefaultAsync();
        if (url == null) return NotFound();
        var path = Path.Combine(environment.ContentRootPath, "uploads", "aid-prescriptions", Path.GetFileName(url));
        if (!System.IO.File.Exists(path)) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return PhysicalFile(path, "application/octet-stream", Path.GetFileName(path));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> ApproveAidRequest(int id, string supportType, int discountPercent, string? adminNote) =>
        ReviewAidAsync(id, true, supportType, discountPercent, adminNote);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> RejectAidRequest(int id, string reason) =>
        ReviewAidAsync(id, false, null, 0, reason);

    private async Task<IActionResult> ReviewAidAsync(int id, bool approve, string? type, int percent, string? note)
    {
        if ((!approve && string.IsNullOrWhiteSpace(note)) || note?.Length > 2000 ||
            (approve && type != AidSupportTypes.FullFree && (type != AidSupportTypes.PartialDiscount || percent is <= 0 or >= 100)))
        {
            TempData["Error"] = "راجع نوع الدعم ونسبة الخصم أو سبب الرفض.";
            return RedirectToAction(nameof(AidRequests));
        }
        await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var aid = await _context.AidRequests.Include(a => a.Request).FirstOrDefaultAsync(a => a.AidRequestId == id);
        if (aid == null) return NotFound();
        if (aid.Status != AidStatuses.Pending)
        {
            TempData["Error"] = "سبق البت في هذا الطلب.";
            return RedirectToAction(nameof(AidRequests));
        }
        if (approve)
        {
            aid.SupportType = type;
            aid.DiscountPercent = type == AidSupportTypes.FullFree ? 100 : percent;
            if (aid.Request is { } order)
            {
                if (order.IsPaid || order.CollectedAt.HasValue || order.FeeAmount <= 0 || order.BeneficiaryId != aid.UserId ||
                    order.Status is not (RequestStatus.Pending or RequestStatus.Approved) ||
                    await _context.AidRequests.AnyAsync(a => a.RequestId == order.RequestId && a.Status == AidStatuses.Approved))
                {
                    TempData["Error"] = "تغيرت حالة الطلب المرتبط ولا يمكن تطبيق الدعم عليه.";
                    return RedirectToAction(nameof(AidRequests));
                }
                aid.SubsidyAmount = Math.Round(order.FeeAmount * aid.DiscountPercent / 100m, 2, MidpointRounding.AwayFromZero);
                if (!await SolidarityFund.CanAllocateAsync(_context, aid.SubsidyAmount))
                {
                    TempData["Error"] = "رصيد صندوق الدعم غير كافٍ لهذا المبلغ. ما زال الطلب قيد المراجعة.";
                    return RedirectToAction(nameof(AidRequests));
                }
                order.FeeAmount -= aid.SubsidyAmount;
            }
        }
        aid.Status = approve ? AidStatuses.Approved : AidStatuses.Rejected;
        aid.AdminNote = note?.Trim();
        aid.ReviewedAt = DateTime.UtcNow;
        aid.ReviewedByAdminId = CurrentUserId;
        await WriteAuditAsync(approve ? "AidRequestApproved" : "AidRequestRejected", nameof(AidRequest), id, aid.ReferenceNumber);
        if (aid.UserId is int userId)
        {
            var decision = approve ? $"تمت الموافقة على دعم بنسبة {aid.DiscountPercent}%." : $"تم رفض الطلب. السبب: {aid.AdminNote}";
            await _notificationService.QueueUsersAsync([userId], $"قرار طلب الدعم {aid.ReferenceNumber}", decision,
                aid.RequestId.HasValue ? $"/Payment/Details/{aid.RequestId}" : "/Support/Inquiries");
        }
        await _context.SaveChangesAsync();
        await tx.CommitAsync();
        await _notificationService.DispatchQueuedAsync();
        TempData["Success"] = "تم حفظ قرار الدعم.";
        return RedirectToAction(nameof(AidRequests));
    }
}
