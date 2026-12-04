using System.Security.Claims;
using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Dawi.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dawi.Controllers
{
    [AllowAnonymous]
    public class SupportController : Controller
    {
        private readonly DawiContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly EmailJsOptions _emailJs;
        private readonly ILogger<SupportController> _logger;
        private readonly INotificationService _notificationService;

        public SupportController(
            DawiContext context,
            IWebHostEnvironment environment,
            IOptions<EmailJsOptions> emailJs,
            ILogger<SupportController> logger,
            INotificationService notificationService)
        {
            _context = context;
            _environment = environment;
            _emailJs = emailJs.Value;
            _logger = logger;
            _notificationService = notificationService;
        }

        private int? CurrentUserId
        {
            get
            {
                var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
                return int.TryParse(raw, out var id) ? id : null;
            }
        }

        // ---------------------- Complaints ----------------------

        [HttpGet]
        public async Task<IActionResult> Complaints()
        {
            var model = new ComplaintViewModel();

            if (CurrentUserId is int userId)
            {
                var user = await _context.Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.UserId == userId);

                if (user != null)
                {
                    model.Name = user.FullName;
                    model.Email = user.Email;
                    model.PhoneNumber = user.PhoneNumber;
                }
            }

            ViewBag.ComplaintTypes = ComplaintTypes.All;
            ViewBag.EmailJs = _emailJs;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Complaints(ComplaintViewModel model)
        {
            if (!ComplaintTypes.IsValid(model.Type))
                ModelState.AddModelError(nameof(model.Type), "يرجى اختيار نوع الشكوى من القائمة.");

            if (!ModelState.IsValid)
            {
                ViewBag.ComplaintTypes = ComplaintTypes.All;
                ViewBag.EmailJs = _emailJs;
                return View(model);
            }

            string? attachmentUrl = null;
            if (model.Attachment is { Length: > 0 })
            {
                var (url, error) = await DocumentUploader.SaveAsync(
                    model.Attachment, _environment, "complaints", "المرفق");

                if (error != null)
                {
                    ModelState.AddModelError(nameof(model.Attachment), error);
                    ViewBag.ComplaintTypes = ComplaintTypes.All;
                    ViewBag.EmailJs = _emailJs;
                    return View(model);
                }

                attachmentUrl = url;
            }

            var now = DateTime.UtcNow;
            var complaint = new Complaint
            {
                ReferenceNumber = await GenerateReferenceNumberAsync(),
                AccessToken = Guid.NewGuid().ToString("N"),
                UserId = CurrentUserId,
                Name = model.Name.Trim(),
                Email = model.Email.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim(),
                Type = model.Type.Trim(),
                Details = model.Details.Trim(),
                AttachmentUrl = attachmentUrl,
                Status = ComplaintStatus.Pending,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.Complaints.Add(complaint);

            await _notificationService.QueueRoleAsync(
                Roles.Admin,
                "شكوى جديدة بانتظار المراجعة",
                $"وصلت شكوى جديدة ({complaint.Type}) من {complaint.Name}. رقم المتابعة: {complaint.ReferenceNumber}",
                "/Admin/Complaints");

            await _context.SaveChangesAsync();
            await _notificationService.DispatchQueuedAsync();

            _logger.LogInformation("Complaint {Reference} created by {Email}",
                complaint.ReferenceNumber, complaint.Email);

            return RedirectToAction(nameof(ComplaintConfirmation),
                new { id = complaint.ComplaintId, token = complaint.AccessToken });
        }

        [HttpGet]
        public async Task<IActionResult> ComplaintConfirmation(int id, string token)
        {
            var complaint = await _context.Complaints.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ComplaintId == id && c.AccessToken == token);

            if (complaint == null)
                return NotFound();

            ViewBag.EmailJs = _emailJs;
            return View(complaint);
        }

        [HttpGet]
        public async Task<IActionResult> TrackComplaint(string? reference, string? email)
        {
            var model = new ComplaintTrackingViewModel
            {
                Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim().ToUpperInvariant(),
                Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim()
            };

            var userId = CurrentUserId;
            if (userId is int uid)
            {
                var accountEmail = await _context.Users.AsNoTracking()
                    .Where(u => u.UserId == uid)
                    .Select(u => u.Email)
                    .FirstOrDefaultAsync();

                model.IsSignedIn = true;

                if (!string.IsNullOrWhiteSpace(accountEmail))
                {
                    model.Email = accountEmail.Trim();
                    var normalizedAccountEmail = accountEmail.Trim().ToLowerInvariant();

                    // شكاوى الحساب: المسجلة باسم المستخدم أو المرسلة ببريده حتى قبل تسجيل الدخول.
                    model.MyComplaints = await _context.Complaints.AsNoTracking()
                        .Where(c => c.UserId == uid || c.Email.ToLower() == normalizedAccountEmail)
                        .OrderByDescending(c => c.CreatedAt)
                        .ToListAsync();

                    // ملء الرقم تلقائيًا بأحدث شكوى عند عدم تحديد رقم.
                    if (string.IsNullOrWhiteSpace(model.Reference) && model.MyComplaints.Count > 0)
                        model.Reference = model.MyComplaints[0].ReferenceNumber;
                }
            }

            if (!string.IsNullOrWhiteSpace(model.Reference))
            {
                model.Searched = true;

                if (model.IsSignedIn && userId is int signedInUserId)
                {
                    // المسجل يرى شكاويه فقط (بالمعرّف أو بالبريد المسجل).
                    var normalizedEmail = model.Email?.Trim().ToLowerInvariant();
                    model.Complaint = await _context.Complaints.AsNoTracking()
                        .FirstOrDefaultAsync(c =>
                            c.ReferenceNumber == model.Reference &&
                            (c.UserId == signedInUserId ||
                             (normalizedEmail != null && c.Email.ToLower() == normalizedEmail)));

                    if (model.Complaint == null)
                        model.Error = "لم نجد شكوى بهذا الرقم مرتبطة بحسابك. اختر الشكوى من القائمة أو تأكد من الرقم.";
                }
                else if (!string.IsNullOrWhiteSpace(model.Email))
                {
                    var normalizedEmail = model.Email.Trim().ToLowerInvariant();
                    model.Complaint = await _context.Complaints.AsNoTracking()
                        .FirstOrDefaultAsync(c =>
                            c.ReferenceNumber == model.Reference &&
                            c.Email.ToLower() == normalizedEmail);

                    if (model.Complaint == null)
                        model.Error = "لم نجد شكوى بهذا الرقم والبريد الإلكتروني. تأكد من البيانات وحاول مرة أخرى.";
                }
                else
                {
                    model.Error = "أدخل رقم الشكوى والبريد الإلكتروني المستخدم عند الإرسال.";
                }
            }
            else if (!string.IsNullOrWhiteSpace(email))
            {
                model.Error = "أدخل رقم الشكوى.";
            }

            return View(model);
        }

        // ---------------------- Suggestions ----------------------

        [HttpGet]
        public async Task<IActionResult> Suggestions()
        {
            var model = new SuggestionViewModel();

            if (CurrentUserId is int userId)
            {
                var user = await _context.Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.UserId == userId);

                if (user != null)
                {
                    model.Name = user.FullName;
                    model.Email = user.Email;
                }
            }

            ViewBag.SuggestionTypes = SuggestionTypes.All;
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Suggestions(SuggestionViewModel model)
        {
            if (!SuggestionTypes.IsValid(model.Type))
                ModelState.AddModelError(nameof(model.Type), "يرجى اختيار نوع المقترح من القائمة.");

            if (!ModelState.IsValid)
            {
                ViewBag.SuggestionTypes = SuggestionTypes.All;
                return View(model);
            }

            var suggestion = new Suggestion
            {
                AccessToken = Guid.NewGuid().ToString("N"),
                UserId = CurrentUserId,
                Name = model.Name.Trim(),
                Email = model.Email.Trim(),
                Type = model.Type.Trim(),
                Details = model.Details.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            _context.Suggestions.Add(suggestion);

            await _notificationService.QueueRoleAsync(
                Roles.Admin,
                "مقترح جديد من المستخدمين",
                $"أرسل {suggestion.Name} مقترحاً جديداً ({suggestion.Type}).",
                "/Admin/Suggestions");

            await _context.SaveChangesAsync();
            await _notificationService.DispatchQueuedAsync();

            _logger.LogInformation("Suggestion {Id} created by {Email}",
                suggestion.SuggestionId, suggestion.Email);

            return RedirectToAction(nameof(SuggestionThanks),
                new { id = suggestion.SuggestionId, token = suggestion.AccessToken });
        }

        [HttpGet]
        public async Task<IActionResult> SuggestionThanks(int id, string token)
        {
            var suggestion = await _context.Suggestions.AsNoTracking()
                .FirstOrDefaultAsync(s => s.SuggestionId == id && s.AccessToken == token);

            if (suggestion == null)
                return NotFound();

            ViewBag.EmailJs = _emailJs;
            return View(suggestion);
        }

        // ---------------------- Inquiries ----------------------

        [HttpGet]
        public IActionResult Inquiries()
        {
            return View();
        }

        // ---------------------- Helpers ----------------------

        private async Task<string> GenerateReferenceNumberAsync()
        {
            for (var attempt = 0; attempt < 12; attempt++)
            {
                var candidate = $"CMP-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(1000, 9999)}";
                var exists = await _context.Complaints.AnyAsync(c => c.ReferenceNumber == candidate);
                if (!exists) return candidate;
            }

            return $"CMP-{DateTime.UtcNow:yyMMdd}-{Guid.NewGuid():N}"[..24];
        }
    }
}
