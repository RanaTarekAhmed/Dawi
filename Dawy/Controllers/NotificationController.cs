using System.Security.Claims;
using Dawi.Data;
using Dawi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    [Authorize]
    public class NotificationController : Controller
    {
        private readonly DawiContext _context;
        private readonly INotificationService _notificationService;

        public NotificationController(DawiContext context, INotificationService notificationService)
        {
            _context = context;
            _notificationService = notificationService;
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        private bool IsAjaxRequest =>
            string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

        [HttpGet]
        public async Task<IActionResult> Index(bool unreadOnly = false)
        {
            var query = _context.Notifications.AsNoTracking().Where(n => n.UserId == CurrentUserId);
            if (unreadOnly) query = query.Where(n => !n.IsRead);

            var items = await query
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();

            return View(items);
        }

        [HttpGet]
        public Task<int> UnreadCount() =>
            _context.Notifications.CountAsync(n => n.UserId == CurrentUserId && !n.IsRead);

        [HttpGet]
        public async Task<IActionResult> Latest()
        {
            var items = await _context.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == CurrentUserId)
                .OrderByDescending(n => n.CreatedAt)
                .Take(6)
                .ToListAsync();

            return Json(items.Select(n => new
            {
                id = n.NotificationId,
                title = n.Title,
                message = n.Message,
                link = n.Link,
                isRead = n.IsRead,
                date = n.CreatedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm")
            }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsRead(int id)
        {
            var notification = await _context.Notifications
                .FirstOrDefaultAsync(n => n.NotificationId == id && n.UserId == CurrentUserId);

            if (notification == null)
                return NotFound();

            if (!notification.IsRead)
            {
                notification.IsRead = true;
                await _context.SaveChangesAsync();
            }

            var unreadCount = await _context.Notifications
                .CountAsync(n => n.UserId == CurrentUserId && !n.IsRead);

            await _notificationService.SyncUnreadCountAsync(CurrentUserId, unreadCount);

            if (IsAjaxRequest)
                return Json(new { ok = true, unreadCount });

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllAsRead()
        {
            await _context.Notifications
                .Where(n => n.UserId == CurrentUserId && !n.IsRead)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));

            await _notificationService.SyncUnreadCountAsync(CurrentUserId, 0);

            if (IsAjaxRequest)
                return Json(new { ok = true, unreadCount = 0 });

            return RedirectToAction(nameof(Index));
        }
    }
}
