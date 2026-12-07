using System.Diagnostics;
using Dawi.Data;
using Dawi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    public class HomeController : Controller
    {
        private readonly DawiContext _context;

        public HomeController(DawiContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            ViewBag.VerifiedPharmaciesCount = await _context.Pharmacies
                .CountAsync(p => p.IsVerified);

            ViewBag.AvailableProductsCount = await _context.Products
                .CountAsync(p => p.Status == ProductStatus.Approved && p.Quantity > 0 && p.ExpiryDate >= today);

            ViewBag.CompletedDeliveriesCount = await _context.Requests
                .CountAsync(r => r.CollectedAt != null);

            ViewBag.ActiveUsersCount = await _context.Users
                .CountAsync(u => u.IsActive);

            return View();
        }

        [HttpGet]
        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
