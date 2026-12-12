using Dawi.Data;
using Dawi.Models;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Services;

public static class SolidarityFund
{
    public static Task<decimal> SubsidiesAsync(DawiContext context) =>
        context.AidRequests.Where(a => a.Status == AidStatuses.Approved).SumAsync(a => a.SubsidyAmount);

    // Call within the same serializable transaction as the allocation.
    public static async Task<bool> CanAllocateAsync(DawiContext context, decimal additionalAmount)
    {
        if (additionalAmount <= 0) return true;
        var income = await context.Requests.Where(r => r.IsPaid &&
            r.Status != RequestStatus.Cancelled && r.Status != RequestStatus.Rejected)
            .SumAsync(r => r.Product.PlatformFee * r.RequestedQuantity);
        return income - await SubsidiesAsync(context) >= additionalAmount;
    }

    public static Task ReleaseAsync(DawiContext context, int requestId) =>
        context.AidRequests.Where(a => a.RequestId == requestId && a.Status == AidStatuses.Approved)
            .ExecuteUpdateAsync(update => update.SetProperty(a => a.SubsidyAmount, 0m));
}
