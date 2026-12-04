using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace Dawi.Services
{
    /// <summary>
    /// Explicitly maps ClaimTypes.NameIdentifier to SignalR's Context.UserIdentifier
    /// so Clients.User(userId.ToString()) targets the exact logged-in user.
    /// </summary>
    public sealed class NameIdentifierUserIdProvider : IUserIdProvider
    {
        public string? GetUserId(HubConnectionContext connection) =>
            connection.User?.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
