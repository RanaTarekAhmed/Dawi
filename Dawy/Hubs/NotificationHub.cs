using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Dawi.Hubs
{
    /// <summary>
    /// Real-time notification hub for authenticated Dawy users.
    /// Users are addressed via ClaimTypes.NameIdentifier mapped by NameIdentifierUserIdProvider.
    /// </summary>
    [Authorize]
    public class NotificationHub : Hub
    {
    }
}
