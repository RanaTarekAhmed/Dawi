using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dawi.Controllers
{
    [Authorize(Roles = Roles.Admin)]
    public partial class AdminController : Controller
    {
        private readonly DawiContext _context;
        private readonly EmailJsOptions _emailJs;
        private readonly INotificationService _notificationService;

        public AdminController(
            DawiContext context,
            IOptions<EmailJsOptions> emailJs,
            INotificationService notificationService)
        {
            _context = context;
            _emailJs = emailJs.Value;
            _notificationService = notificationService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewBag.Finance = await FinanceSummaryAsync();
            ViewBag.TotalUsers = await _context.Users.CountAsync();
            ViewBag.VerifiedPharmacies = await _context.Pharmacies.CountAsync(p => p.IsVerified);
            ViewBag.UnverifiedPharmacies = await _context.Pharmacies.CountAsync(p => !p.IsVerified);

            ViewBag.AdminPendingProducts = await _context.Products.CountAsync(p => p.Status == ProductStatus.AdminPending);
            ViewBag.PendingProducts = await _context.Products.CountAsync(p => p.Status == ProductStatus.Pending);
            ViewBag.ApprovedProducts = await _context.Products.CountAsync(p => p.Status == ProductStatus.Approved);
            ViewBag.RejectedProducts = await _context.Products.CountAsync(p => p.Status == ProductStatus.Rejected);

            ViewBag.TotalRequests = await _context.Requests.CountAsync();
            ViewBag.UnreadNotifications = await _context.Notifications
                .CountAsync(n => n.UserId == CurrentUserId && !n.IsRead);

            ViewBag.OpenComplaints = await _context.Complaints
                .CountAsync(c => c.Status != ComplaintStatus.Resolved && c.Status != ComplaintStatus.Rejected);
            ViewBag.TotalSuggestions = await _context.Suggestions.CountAsync(s => !s.IsReviewed);

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Users(string? role, string? search, bool includeInactive = true)
        {
            var query = _context.Users.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(role)) query = query.Where(u => u.Role == role);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(u => u.FullName.Contains(term) || u.Email.Contains(term));
            }



            if (!includeInactive) query = query.Where(u => u.IsActive);
            var users = await query
                .OrderBy(u => u.FullName)
                .ToListAsync();

            ViewBag.Role = role;
            ViewBag.Search = search;
            ViewBag.IncludeInactive = includeInactive;

            return View(users);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetUserStatus(int id, bool isActive)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                TempData["Error"] = "User not found.";
                return RedirectToAction(nameof(Users));
            }



            if (user.UserId == CurrentUserId && !isActive)
            {
                TempData["Error"] = "You cannot deactivate your own account.";
                return RedirectToAction(nameof(Users));
            }

            user.IsActive = isActive;
            await WriteAuditAsync("UserStatusChanged", nameof(User), user.UserId, $"IsActive={isActive}");
            await _context.SaveChangesAsync();

            TempData["Success"] = isActive ? "User account activated." : "User account deactivated.";
            return RedirectToAction(nameof(Users));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetUserRole(int id, string role)
        {
            if (!new[] { Roles.Donor, Roles.Beneficiary, Roles.Pharmacist, Roles.Admin }.Contains(role))
            {
                TempData["Error"] = "Invalid role.";
                return RedirectToAction(nameof(Users));
            }
            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                TempData["Error"] = "User not found.";
                return RedirectToAction(nameof(Users));
            }
            var oldRole = user.Role;
            user.Role = role;
            await WriteAuditAsync("UserRoleChanged", nameof(User), user.UserId, $"{oldRole} -> {role}");
            await _context.SaveChangesAsync();
            TempData["Success"] = $"User role updated from {oldRole} to {role}.";
            return RedirectToAction(nameof(Users));
        }

        [HttpGet]
        public async Task<IActionResult> Pharmacies(bool? verified = null, string? search = null, string? reviewStatus = null)
        {
            var query = _context.Pharmacies.AsNoTracking().Include(p => p.Pharmacist).AsQueryable();
            if (verified.HasValue) query = query.Where(p => p.IsVerified == verified.Value);
            if (!string.IsNullOrWhiteSpace(reviewStatus)) query = query.Where(p => p.RegistrationStatus == reviewStatus);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(p =>
                    p.PharmacyName.Contains(term) ||
                    p.City.Contains(term));


            }

            var pharmacies = await query
                .OrderBy(p => p.PharmacyName)
                .ToListAsync();

            ViewBag.Verified = verified;
            ViewBag.Search = search;
            ViewBag.ReviewStatus = reviewStatus;

            return View(pharmacies);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyPharmacy(int id, bool verified = true)
        {
            var pharmacy = await _context.Pharmacies.FindAsync(id);
            if (pharmacy == null)
            {
                TempData["Error"] = "Pharmacy not found.";
                return RedirectToAction(nameof(Pharmacies));
            }

            if (verified)
            {
                if (string.IsNullOrEmpty(pharmacy.LicenseDocumentUrl) || string.IsNullOrEmpty(pharmacy.IdentityDocumentUrl))
                {
                    TempData["Error"] = "لا يمكن الاعتماد قبل رفع أوراق التقديم كاملة.";
                    return RedirectToAction(nameof(Pharmacies));
                }

                pharmacy.RegistrationStatus = PharmacyRegistrationStatus.Approved;
                pharmacy.RegistrationRejectionReason = null;
                pharmacy.ReviewedAt = DateTime.UtcNow;
                pharmacy.ReviewedByAdminId = CurrentUserId;
            }

            pharmacy.IsVerified = verified;
            await WriteAuditAsync("PharmacyVerificationChanged", nameof(Pharmacy), id,
                $"IsVerified={verified}, RegistrationStatus={pharmacy.RegistrationStatus}");

            if (pharmacy.PharmacistId.HasValue)
            {
                var title = verified ? "اعتماد الصيدلية" : "إلغاء اعتماد الصيدلية";
                var message = verified
                    ? $"تمت مراجعة أوراق صيدليتك '{pharmacy.PharmacyName}' واعتمادها. يمكنك الآن استقبال التبرعات."
                    : "تم إلغاء اعتماد صيدليتك.";
                await _notificationService.QueueUsersAsync(
                    new[] { pharmacy.PharmacistId.Value },
                    title,
                    message,
                    "/Pharmacy/MyPharmacies");
            }

            await _context.SaveChangesAsync();
            await _notificationService.DispatchQueuedAsync();
            TempData["Success"] = verified ? "تمت مراجعة الأوراق واعتماد الصيدلية." : "تم إلغاء اعتماد الصيدلية.";
            return RedirectToAction(nameof(Pharmacies));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectPharmacyRegistration(int id, string? reason)
        {
            var pharmacy = await _context.Pharmacies.FindAsync(id);
            if (pharmacy == null)
            {
                TempData["Error"] = "Pharmacy not found.";
                return RedirectToAction(nameof(Pharmacies));
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "يرجى كتابة سبب رفض أوراق التقديم.";
                return RedirectToAction(nameof(Pharmacies));
            }

            var cleanReason = reason.Trim();
            pharmacy.RegistrationStatus = PharmacyRegistrationStatus.Rejected;
            pharmacy.RegistrationRejectionReason = cleanReason;
            pharmacy.IsVerified = false;
            pharmacy.ReviewedAt = DateTime.UtcNow;
            pharmacy.ReviewedByAdminId = CurrentUserId;

            await WriteAuditAsync("PharmacyRegistrationRejected", nameof(Pharmacy), id, cleanReason);

            if (pharmacy.PharmacistId.HasValue)
            {
                await _notificationService.QueueUsersAsync(
                    new[] { pharmacy.PharmacistId.Value },
                    "رفض أوراق الصيدلية",
                    $"تم رفض أوراق صيدليتك '{pharmacy.PharmacyName}'. السبب: {cleanReason}. يمكنك تعديل الأوراق وإعادة الإرسال.",
                    "/Pharmacy/Edit/" + id);
            }

            await _context.SaveChangesAsync();
            await _notificationService.DispatchQueuedAsync();
            TempData["Success"] = "تم رفض أوراق التقديم وإبلاغ الصيدلي بالسبب.";
            return RedirectToAction(nameof(Pharmacies));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReopenPharmacyRegistration(int id)
        {
            var pharmacy = await _context.Pharmacies.FindAsync(id);
            if (pharmacy == null)
            {
                TempData["Error"] = "Pharmacy not found.";
                return RedirectToAction(nameof(Pharmacies));
            }

            pharmacy.RegistrationStatus = PharmacyRegistrationStatus.Pending;
            pharmacy.RegistrationRejectionReason = null;
            await WriteAuditAsync("PharmacyRegistrationReopened", nameof(Pharmacy), id, "Reopened for review");

            if (pharmacy.PharmacistId.HasValue)
            {
                await _notificationService.QueueUsersAsync(
                    new[] { pharmacy.PharmacistId.Value },
                    "إعادة فتح مراجعة الصيدلية",
                    "تمت إعادة طلب مراجعة صيدليتك. تأكد من تحديث الأوراق إذا لزم الأمر.",
                    "/Pharmacy/Edit/" + id);
            }

            await _context.SaveChangesAsync();
            await _notificationService.DispatchQueuedAsync();
            TempData["Success"] = "تمت إعادة الصيدلية إلى قائمة المراجعة.";
            return RedirectToAction(nameof(Pharmacies));
        }

        [HttpGet]
        public async Task<IActionResult> Products(string? status = null, string? search = null)
        {
            var query = _context.Products.AsNoTracking().Include(p => p.Donor).Include(p => p.Pharmacy).AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) query = query.Where(p => p.Status == status);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(p => p.ProductName.Contains(term) || p.Category.Contains(term));
            }

            var products = await query
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync();

            ViewBag.Status = status;
            ViewBag.Search = search;

            return View(products);

        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ModerateProduct(int id, string status, string? reason = null)
        {
            if (status != ProductStatus.Approved && status != ProductStatus.Rejected)
            {
                TempData["Error"] = "Status must be Approved or Rejected.";
                return RedirectToAction(nameof(Products));
            }

            var product = await _context.Products
                .Include(p => p.Pharmacy)
                .FirstOrDefaultAsync(p => p.ProductId == id);
            if (product == null)
            {
                TempData["Error"] = "Product not found.";
                return RedirectToAction(nameof(Products));
            }

            if (product.Status != ProductStatus.AdminPending)
            {
                TempData["Error"] = product.Status == ProductStatus.Pending
                    ? "تمت مراجعة هذا التبرع إدارياً وهو الآن بانتظار فحص الصيدلية."
                    : "تمت مراجعة هذا التبرع مسبقاً.";
                return RedirectToAction(nameof(Products));
            }

            var cleanReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

            if (status == ProductStatus.Approved)
            {
                var isDirectWithoutPharmacy = product.ListingFlow == ListingFlows.DirectC2C && !product.PharmacyId.HasValue;
                product.RejectionReason = null;

                if (!isDirectWithoutPharmacy && product.Pharmacy?.IsVerified != true)
                {
                    TempData["Error"] = "يلزم اختيار صيدلية معتمدة قبل الموافقة.";
                    return RedirectToAction(nameof(Products));
                }
                if (isDirectWithoutPharmacy)
                {
                    product.Status = ProductStatus.Approved;

                    await WriteAuditAsync("AdminDirectListingApproved", nameof(Product), id,
                        $"Direct C2C listing approved directly for catalog: {product.ProductName}");

                    await _notificationService.QueueUsersAsync(
                        new[] { product.DonorId },
                        "تم اعتماد ونشر عرضك",
                        $"تمت مراجعة واعتماد عرضك المباشر '{product.ProductName}' وأصبح متاحاً للمستفيدين الآن.",
                        $"/Donation/Details/{product.ProductId}");

                    await _notificationService.QueueRoleAsync(
                        Roles.Beneficiary,
                        "مستلزم/جهاز طبي متاح الآن",
                        $"أصبح '{product.ProductName}' متاحاً للتبادل المباشر بكمية {product.Quantity}.",
                        $"/Category/Details/{product.ProductId}",
                        excludeUserIds: new[] { product.DonorId });

                    TempData["Success"] = "تم اعتماد العرض المباشر (C2C) ونشره في الكتالوج.";
                }
                else
                {
                    product.Status = ProductStatus.Pending;

                    await WriteAuditAsync("AdminDonationApproved", nameof(Product), id,
                        $"Sent to pharmacy for inspection: {product.Pharmacy?.PharmacyName ?? "—"}");

                    var pharmacistId = product.Pharmacy?.PharmacistId;
                    if (pharmacistId.HasValue)
                    {
                        await _notificationService.QueueUsersAsync(
                            new[] { pharmacistId.Value },
                            "تبرع جديد بانتظار الفحص",
                            $"اجتاز تبرع '{product.ProductName}' المراجعة الإدارية وهو بانتظار فحصك في الصيدلية.",
                            $"/Inspection/Details/{product.ProductId}");
                    }

                    await _notificationService.QueueUsersAsync(
                        new[] { product.DonorId },
                        "تحديث حالة التبرع",
                        $"تمت المراجعة الإدارية لتبرعك '{product.ProductName}' وهو الآن بانتظار فحص الصيدلية.",
                        $"/Donation/Details/{product.ProductId}");

                    TempData["Success"] = "تمت المراجعة الإدارية وإرسال التبرع للصيدلية لفحصه.";
                }
            }
            else
            {
                product.Status = ProductStatus.Rejected;
                product.RejectionReason = cleanReason;

                await WriteAuditAsync("AdminDonationRejected", nameof(Product), id, cleanReason ?? "Rejected by admin");
                await _notificationService.QueueUsersAsync(
                    new[] { product.DonorId },
                    "تم رفض تبرعك",
                    $"نعتذر، لم يتم قبول تبرعك '{product.ProductName}' بعد المراجعة الإدارية." +
                    (cleanReason != null ? $" السبب: {cleanReason}" : string.Empty),
                    $"/Donation/Details/{product.ProductId}");

                TempData["Success"] = "تم رفض التبرع وإبلاغ المتبرع.";
            }

            await _context.SaveChangesAsync();
            await _notificationService.DispatchQueuedAsync();
            return RedirectToAction(nameof(Products));
        }

        // ---------------------- Support: Complaints ----------------------

        [HttpGet]
        public async Task<IActionResult> Complaints(string? status = null, string? search = null)
        {
            var query = _context.Complaints.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
                query = query.Where(c => c.Status == status);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(c =>
                    c.ReferenceNumber.Contains(term) ||
                    c.Name.Contains(term) ||
                    c.Email.Contains(term) ||
                    c.Details.Contains(term));
            }

            var complaints = await query
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync();

            ViewBag.Status = status;
            ViewBag.Search = search;
            ViewBag.Statuses = ComplaintStatus.All;
            ViewBag.PendingCount = await _context.Complaints.CountAsync(c => c.Status == ComplaintStatus.Pending);
            ViewBag.InReviewCount = await _context.Complaints.CountAsync(c => c.Status == ComplaintStatus.InReview);
            ViewBag.ResolvedCount = await _context.Complaints.CountAsync(c => c.Status == ComplaintStatus.Resolved);
            ViewBag.RejectedCount = await _context.Complaints.CountAsync(c => c.Status == ComplaintStatus.Rejected);

            return View(complaints);
        }

        [HttpGet]
        public async Task<IActionResult> ComplaintDetails(int id)
        {
            var complaint = await _context.Complaints
                .AsNoTracking()
                .Include(c => c.User)
                .FirstOrDefaultAsync(c => c.ComplaintId == id);

            if (complaint == null) return NotFound();

            ViewBag.Statuses = ComplaintStatus.All;
            ViewBag.EmailJs = _emailJs;
            return View(complaint);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateComplaintStatus(int id, string status, string? reply)
        {
            if (!ComplaintStatus.IsValid(status))
            {
                TempData["Error"] = "حالة الشكوى غير صحيحة.";
                return RedirectToAction(nameof(ComplaintDetails), new { id });
            }

            var complaint = await _context.Complaints.FirstOrDefaultAsync(c => c.ComplaintId == id);
            if (complaint == null) return NotFound();

            var cleanReply = string.IsNullOrWhiteSpace(reply) ? null : reply.Trim();
            if (cleanReply?.Length > 4000)
            {
                TempData["Error"] = "نص الرد طويل جداً (الحد الأقصى 4000 حرف).";
                return RedirectToAction(nameof(ComplaintDetails), new { id });
            }

            var oldStatus = complaint.Status;
            complaint.Status = status;
            complaint.UpdatedAt = DateTime.UtcNow;

            if (cleanReply != null)
            {
                complaint.AdminReply = cleanReply;
                complaint.RepliedAt = DateTime.UtcNow;
                complaint.ReplyEmailSentAt = null;
            }

            await WriteAuditAsync("ComplaintStatusChanged", nameof(Complaint), id,
                $"{oldStatus} -> {status}" + (cleanReply != null ? "; reply saved" : string.Empty));

            var complainant = await _context.Users
                .FirstOrDefaultAsync(u => u.Email == complaint.Email);

            if (complainant != null)
            {
                var message = $"تم تحديث حالة شكواك رقم {complaint.ReferenceNumber} إلى: {ComplaintStatus.Label(status)}.";
                if (cleanReply != null)
                    message += $" رد الإدارة: {cleanReply}";

                await _notificationService.QueueUsersAsync(
                    new[] { complainant.UserId },
                    "تحديث حالة الشكوى",
                    message,
                    "/Support/TrackComplaint");
            }

            await _context.SaveChangesAsync();
            await _notificationService.DispatchQueuedAsync();

            TempData["Success"] = cleanReply != null
                ? "تم تحديث حالة الشكوى وحفظ الرد."
                : "تم تحديث حالة الشكوى.";

            if (cleanReply != null)
                return RedirectToAction(nameof(SendComplaintReply), new { id });

            return RedirectToAction(nameof(ComplaintDetails), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> SendComplaintReply(int id)
        {
            var complaint = await _context.Complaints
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ComplaintId == id);

            if (complaint == null) return NotFound();

            if (string.IsNullOrWhiteSpace(complaint.AdminReply))
            {
                TempData["Error"] = "لا يوجد رد محفوظ لإرساله.";
                return RedirectToAction(nameof(ComplaintDetails), new { id });
            }

            ViewBag.EmailJs = _emailJs;
            return View(complaint);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkComplaintReplySent(int id)
        {
            var complaint = await _context.Complaints.FirstOrDefaultAsync(c => c.ComplaintId == id);
            if (complaint == null) return NotFound();

            complaint.ReplyEmailSentAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return Json(new { ok = true });
        }

        // ---------------------- Support: Suggestions ----------------------

        [HttpGet]
        public async Task<IActionResult> Suggestions(string? search = null, bool? reviewed = null)
        {
            var query = _context.Suggestions.AsNoTracking().AsQueryable();

            if (reviewed.HasValue)
                query = query.Where(s => s.IsReviewed == reviewed.Value);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(s =>
                    s.Name.Contains(term) ||
                    s.Email.Contains(term) ||
                    s.Type.Contains(term) ||
                    s.Details.Contains(term));
            }

            var suggestions = await query
                .OrderByDescending(s => s.CreatedAt)
                .ToListAsync();

            ViewBag.Search = search;
            ViewBag.Reviewed = reviewed;
            ViewBag.UnreviewedCount = await _context.Suggestions.CountAsync(s => !s.IsReviewed);
            return View(suggestions);
        }

        [HttpGet]
        public async Task<IActionResult> SuggestionDetails(int id)
        {
            var suggestion = await _context.Suggestions
                .AsNoTracking()
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.SuggestionId == id);

            if (suggestion == null) return NotFound();

            return View(suggestion);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetSuggestionReviewed(int id, bool reviewed = true)
        {
            var suggestion = await _context.Suggestions.FirstOrDefaultAsync(s => s.SuggestionId == id);
            if (suggestion == null) return NotFound();

            suggestion.IsReviewed = reviewed;
            await WriteAuditAsync("SuggestionReviewChanged", nameof(Suggestion), id, $"IsReviewed={reviewed}");
            await _context.SaveChangesAsync();

            TempData["Success"] = reviewed ? "تم تعليم المقترح كمراجَع." : "تم إرجاع المقترح لقائمة غير المراجعة.";
            return RedirectToAction(nameof(SuggestionDetails), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePharmacy(int id)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var pharmacy = await _context.Pharmacies.FindAsync(id);
            if (pharmacy == null) return NotFound();
            if (await _context.Requests.AnyAsync(r => r.Product.PharmacyId == id && r.CollectedAt == null &&
                (r.Status == RequestStatus.Pending || r.Status == RequestStatus.Approved)))
            {
                TempData["ErrorMessage"] = "لا يمكن حذف الصيدلية ما دامت لديها طلبات نشطة لم تُسلّم.";
                return RedirectToAction(nameof(Pharmacies));
            }
            var products = await _context.Products.Where(p => p.PharmacyId == id)
                .Select(p => new { Product = p, HasOrders = p.Requests.Any() }).ToListAsync();
            foreach (var row in products)
            {
                var p = row.Product;
                p.PharmacyId = null;
                if (p.Status != ProductStatus.Rejected)
                {
                    p.Status = row.HasOrders ? ProductStatus.Rejected : ProductStatus.AdminPending;
                    p.RejectionReason = row.HasOrders ? "أُغلق العرض بعد حذف الصيدلية." : null;
                }
            }
            _context.Pharmacies.Remove(pharmacy);
            await WriteAuditAsync("PharmacyDeleted", nameof(Pharmacy), id, pharmacy.PharmacyName);
            if (pharmacy.PharmacistId is int pharmacist)
                await _notificationService.QueueUsersAsync([pharmacist], "حذف الصيدلية",
                    $"حذفت الإدارة صيدلية {pharmacy.PharmacyName}.", "/Pharmacy/MyPharmacies");
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            await _notificationService.DispatchQueuedAsync();
            TempData["Success"] = "تم حذف الصيدلية.";
            return RedirectToAction(nameof(Pharmacies));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProductCategory(int id, string targetAudience, string category,
            string? subCategory, [FromServices] IPricingCalculator calculator)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var product = await _context.Products.Include(p => p.Pharmacy).SingleOrDefaultAsync(p => p.ProductId == id);
            if (product == null) return NotFound();
            var flow = MedicalCategories.GetListingFlow(category);
            var pricing = calculator.Calculate(flow, product.OriginalPharmacyPrice, product.SellerPrice);
            if (product.Status is not (ProductStatus.AdminPending or ProductStatus.Pending) ||
                !MedicalCategories.IsValidCategory(targetAudience, category) ||
                !MedicalCategories.IsValidSubCategory(targetAudience, category, subCategory) ||
                (flow == ListingFlows.PharmacyMediated && (product.Pharmacy?.IsVerified != true ||
                    product.ExpiryDate < DateOnly.FromDateTime(DateTime.Today.AddMonths(3)))) || !pricing.IsValid)
            {
                TempData["Error"] = pricing.ErrorMessage ?? "راجع التصنيف وحالة العرض والصيدلية والصلاحية قبل الحفظ.";
                return RedirectToAction(nameof(Products));
            }
            product.TargetAudience = targetAudience;
            product.Category = category;
            product.SubCategory = subCategory;
            product.ListingFlow = flow;
            product.Status = ProductStatus.AdminPending;
            pricing.ApplyTo(product);
            await WriteAuditAsync("ProductCategoryUpdated", nameof(Product), id, $"{targetAudience} / {category} / {subCategory}");
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            TempData["Success"] = "تم تحديث التصنيف.";
            return RedirectToAction(nameof(Products));
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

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



