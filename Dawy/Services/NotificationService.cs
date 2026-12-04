using Dawi.Data;
using Dawi.Hubs;
using Dawi.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Services
{
    public interface INotificationService
    {
        /// <summary>
        /// Stages notifications in DbContext without calling SaveChangesAsync yet.
        /// Call DispatchQueuedAsync() immediately after SaveChangesAsync() (and any transaction CommitAsync()).
        /// </summary>
        Task QueueUsersAsync(
            IEnumerable<int> userIds,
            string title,
            string message,
            string? link);

        /// <summary>
        /// Stages notifications for all active users in the given role without calling SaveChangesAsync yet.
        /// </summary>
        Task QueueRoleAsync(
            string role,
            string title,
            string message,
            string? link,
            IEnumerable<int>? excludeUserIds = null);

        /// <summary>
        /// Pushes all staged notifications that now have persisted IDs over SignalR.
        /// Must be called after SaveChangesAsync() and transaction commit.
        /// </summary>
        Task DispatchQueuedAsync();

        /// <summary>
        /// Persists notifications to SQL Server and immediately pushes them live via SignalR.
        /// </summary>
        Task NotifyUsersAsync(
            IEnumerable<int> userIds,
            string title,
            string message,
            string? link);

        /// <summary>
        /// Persists notifications for all active users in a role and pushes them live via SignalR.
        /// </summary>
        Task NotifyRoleAsync(
            string role,
            string title,
            string message,
            string? link,
            IEnumerable<int>? excludeUserIds = null);

        /// <summary>
        /// Pushes the latest unread count to a user's active SignalR connections (e.g. after MarkAsRead).
        /// </summary>
        Task SyncUnreadCountAsync(int userId, int unreadCount);
    }

    public sealed class NotificationService : INotificationService
    {
        private readonly DawiContext _context;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ILogger<NotificationService> _logger;
        private readonly List<Notification> _pendingNotifications = new();

        public NotificationService(
            DawiContext context,
            IHubContext<NotificationHub> hubContext,
            ILogger<NotificationService> logger)
        {
            _context = context;
            _hubContext = hubContext;
            _logger = logger;
        }

        public async Task QueueUsersAsync(
            IEnumerable<int> userIds,
            string title,
            string message,
            string? link)
        {
            var ids = userIds.Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0)
                return;

            var now = DateTime.UtcNow;
            var entries = ids.Select(id => new Notification
            {
                UserId = id,
                Title = title,
                Message = message,
                Link = link,
                IsRead = false,
                CreatedAt = now
            }).ToList();

            await _context.Notifications.AddRangeAsync(entries);
            _pendingNotifications.AddRange(entries);
        }

        public async Task QueueRoleAsync(
            string role,
            string title,
            string message,
            string? link,
            IEnumerable<int>? excludeUserIds = null)
        {
            var excluded = excludeUserIds?.Where(id => id > 0).ToHashSet() ?? new HashSet<int>();

            var ids = await _context.Users
                .AsNoTracking()
                .Where(u => u.Role == role && u.IsActive && !excluded.Contains(u.UserId))
                .Select(u => u.UserId)
                .ToListAsync();

            await QueueUsersAsync(ids, title, message, link);
        }

        public async Task DispatchQueuedAsync()
        {
            if (_pendingNotifications.Count == 0)
                return;

            var batch = _pendingNotifications
                .Where(n => n.NotificationId > 0)
                .ToList();
            _pendingNotifications.Clear();

            if (batch.Count == 0)
                return;

            var targetUserIds = batch.Select(n => n.UserId).Distinct().ToList();

            var unreadCounts = await _context.Notifications
                .AsNoTracking()
                .Where(n => targetUserIds.Contains(n.UserId) && !n.IsRead)
                .GroupBy(n => n.UserId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count);

            foreach (var notification in batch)
            {
                var unreadCount = unreadCounts.GetValueOrDefault(notification.UserId, 1);
                var payload = new
                {
                    id = notification.NotificationId,
                    title = notification.Title,
                    message = notification.Message,
                    link = notification.Link,
                    createdAt = notification.CreatedAt,
                    unreadCount
                };

                try
                {
                    await _hubContext.Clients
                        .User(notification.UserId.ToString())
                        .SendAsync("ReceiveNotification", payload);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Failed to push SignalR notification {NotificationId} to user {UserId}. Persisted in SQL Server.",
                        notification.NotificationId,
                        notification.UserId);
                }
            }
        }

        public async Task NotifyUsersAsync(
            IEnumerable<int> userIds,
            string title,
            string message,
            string? link)
        {
            await QueueUsersAsync(userIds, title, message, link);
            if (_pendingNotifications.Count == 0)
                return;

            await _context.SaveChangesAsync();
            await DispatchQueuedAsync();
        }

        public async Task NotifyRoleAsync(
            string role,
            string title,
            string message,
            string? link,
            IEnumerable<int>? excludeUserIds = null)
        {
            await QueueRoleAsync(role, title, message, link, excludeUserIds);
            if (_pendingNotifications.Count == 0)
                return;

            await _context.SaveChangesAsync();
            await DispatchQueuedAsync();
        }

        public async Task SyncUnreadCountAsync(int userId, int unreadCount)
        {
            if (userId <= 0)
                return;

            try
            {
                await _hubContext.Clients
                    .User(userId.ToString())
                    .SendAsync("UnreadCountUpdated", new { unreadCount = Math.Max(0, unreadCount) });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to sync SignalR unread count to user {UserId}.", userId);
            }
        }
    }
}
