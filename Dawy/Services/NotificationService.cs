using Dawi.Data;
using Dawi.Models;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Services
{
    public static class NotificationService
    {
        // يضيف إشعارات للمستخدمين المحددين بدون SaveChanges (المستدعي يحفظ).
        public static async Task NotifyUsersAsync(
            DawiContext context,
            IEnumerable<int> userIds,
            string title,
            string message,
            string? link)
        {
            var ids = userIds.Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0) return;

            var now = DateTime.UtcNow;
            await context.Notifications.AddRangeAsync(ids.Select(id => new Notification
            {
                UserId = id,
                Title = title,
                Message = message,
                Link = link,
                IsRead = false,
                CreatedAt = now
            }));
        }

        public static async Task NotifyRoleAsync(
            DawiContext context,
            string role,
            string title,
            string message,
            string? link)
        {
            var ids = await context.Users
                .AsNoTracking()
                .Where(u => u.Role == role && u.IsActive)
                .Select(u => u.UserId)
                .ToListAsync();

            await NotifyUsersAsync(context, ids, title, message, link);
        }
    }
}
