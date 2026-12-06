using Dawi.Data;
using Dawi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    public class SearchController : Controller
    {
        private readonly DawiContext _context;

        public SearchController(DawiContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Suggestions(string? term)
        {
            if (string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
                return Json(Array.Empty<object>());

            var value = term.Trim();

            var categories = MedicalCategories.AllDefinitions
                .Where(c => c.Name.Contains(value, StringComparison.OrdinalIgnoreCase))
                .Select(c => new { text = c.Name, type = "تصنيف", url = "/Category?category=" + c.Name })
                .Take(4)
                .ToList();

            try
            {
                var products = await _context.Products.AsNoTracking()
                    .Where(p => p.Status == ProductStatus.Approved && p.Quantity > 0 &&
                        (p.ProductName.Contains(value) || p.Category.Contains(value) ||
                         (p.SubCategory != null && p.SubCategory.Contains(value))))
                    .OrderBy(p => p.ProductName)
                    .Select(p => new { text = p.ProductName, type = "منتج", url = "/Category?search=" + p.ProductName })
                    .Take(6).ToListAsync();

                var pharmacies = await _context.Pharmacies.AsNoTracking()
                    .Where(p => p.IsVerified && (p.PharmacyName.Contains(value) ||
                        p.City.Contains(value) || p.Governorate.Contains(value)))
                    .OrderBy(p => p.PharmacyName)
                    .Select(p => new { text = p.PharmacyName, type = "صيدلية", url = "/Pharmacy/Details/" + p.PharmacyId })
                    .Take(4).ToListAsync();

                return Json(products.Cast<object>()
                    .Concat(pharmacies)
                    .Concat(categories)
                    .Take(10));
            }
            catch (Exception ex)
            {
                // Search must still suggest known categories if the database is unavailable.
                _ = ex;
                return Json(categories.Cast<object>().Take(10));
            }
        }
    }
}
