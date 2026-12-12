using Dawi.Data;
using Dawi.Models;
using Dawi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dawi.Controllers
{
    [AllowAnonymous]
    public class CategoryController : Controller
    {
        private readonly DawiContext _context;
        private readonly IPricingCalculator _pricingCalculator;

        public CategoryController(DawiContext context, IPricingCalculator pricingCalculator)
        {
            _context = context;
            _pricingCalculator = pricingCalculator;
        }

        // GET: /Category
        [HttpGet]
        public async Task<IActionResult> Index(
            string? audience,
            string? category,
            string? subCategory,
            string? flow,
            string? search,
            string? governorate,
            string? city,
            string? sortBy)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            var baseQuery = _context.Products
                .AsNoTracking()
                .Include(p => p.Pharmacy)
                .Where(p => p.Status == ProductStatus.Approved && (p.ListingFlow == ListingFlows.DirectC2C || (p.Pharmacy != null && p.Pharmacy.IsVerified))
                         && p.Quantity > 0
                         && p.ExpiryDate >= today);

            var query = baseQuery.AsQueryable();

            var normalizedAudience = MedicalCategories.Audiences.IsValid(audience) ? audience : null;
            if (!string.IsNullOrWhiteSpace(normalizedAudience))
            {
                query = query.Where(p => p.TargetAudience == normalizedAudience);
            }

            if (!string.IsNullOrWhiteSpace(category) && category != "الكل")
            {
                query = query.Where(p => p.Category == category);
            }

            if (!string.IsNullOrWhiteSpace(subCategory) && subCategory != "الكل")
            {
                query = query.Where(p => p.SubCategory == subCategory);
            }

            if (!string.IsNullOrWhiteSpace(flow) && ListingFlows.IsValid(flow))
            {
                query = query.Where(p => p.ListingFlow == flow);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var trimmedSearch = search.Trim();
                query = query.Where(p =>
                    p.ProductName.Contains(trimmedSearch) ||
                    p.Category.Contains(trimmedSearch) ||
                    (p.SubCategory != null && p.SubCategory.Contains(trimmedSearch)));
            }

            if (!string.IsNullOrWhiteSpace(governorate) && governorate != "الكل")
            {
                var trimmedGov = governorate.Trim();
                query = query.Where(p =>
                    (p.Pharmacy != null && p.Pharmacy.Governorate == trimmedGov) ||
                    (p.Pharmacy == null && p.Governorate == trimmedGov));
            }

            if (!string.IsNullOrWhiteSpace(city) && city != "الكل")
            {
                var trimmedCity = city.Trim();
                query = query.Where(p => p.Pharmacy != null && p.Pharmacy.City == trimmedCity);
            }

            query = sortBy switch
            {
                "quantity" => query.OrderByDescending(p => p.Quantity),
                "expiry" => query.OrderBy(p => p.ExpiryDate),
                "price_asc" => query.OrderBy(p => p.FinalBeneficiaryPrice),
                "price_desc" => query.OrderByDescending(p => p.FinalBeneficiaryPrice),
                _ => query.OrderByDescending(p => p.CreatedAt)
            };

            var products = await query.ToListAsync();

            var countQuery = string.IsNullOrWhiteSpace(normalizedAudience)
                ? baseQuery
                : baseQuery.Where(p => p.TargetAudience == normalizedAudience);

            var categoryCounts = await countQuery
                .GroupBy(p => p.Category)
                .Select(g => new { Category = g.Key, Count = g.Count() })
                .ToDictionaryAsync(k => k.Category, v => v.Count);

            var humanCount = await baseQuery.CountAsync(p => p.TargetAudience == MedicalCategories.Audiences.Human);
            var vetCount = await baseQuery.CountAsync(p => p.TargetAudience == MedicalCategories.Audiences.Veterinary);

            var availableCities = await _context.Pharmacies
                .AsNoTracking()
                .Where(p => p.IsVerified && !string.IsNullOrEmpty(p.City))
                .Select(p => p.City)
                .Distinct()
                .OrderBy(c => c)
                .ToListAsync();

            ViewBag.Categories = MedicalCategories.GetByAudience(normalizedAudience);
            ViewBag.SubCategories = !string.IsNullOrWhiteSpace(category)
                ? MedicalCategories.GetSubCategories(normalizedAudience, category)
                : Array.Empty<string>();
            ViewBag.CategoryCounts = categoryCounts;
            ViewBag.HumanCount = humanCount;
            ViewBag.VetCount = vetCount;
            ViewBag.TotalAvailableCount = humanCount + vetCount;
            ViewBag.Cities = availableCities;
            ViewBag.Governorates = EgyptianGovernorates.All;
            ViewBag.PricingOptions = _pricingCalculator.Options;
            ViewBag.CurrentAudience = normalizedAudience;
            ViewBag.CurrentCategory = category;
            ViewBag.CurrentSubCategory = subCategory;
            ViewBag.CurrentFlow = flow;
            ViewBag.CurrentSearch = search;
            ViewBag.CurrentGovernorate = governorate;
            ViewBag.CurrentCity = city;
            ViewBag.CurrentSort = sortBy;

            return View(products);
        }

        // GET: /Category/Details/5
        [HttpGet]
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
                return NotFound();

            var today = DateOnly.FromDateTime(DateTime.Today);

            var product = await _context.Products
                .AsNoTracking()
                .Include(p => p.Pharmacy)
                .FirstOrDefaultAsync(p =>
                    p.ProductId == id
                    && p.Status == ProductStatus.Approved && (p.ListingFlow == ListingFlows.DirectC2C || (p.Pharmacy != null && p.Pharmacy.IsVerified))
                    && p.ExpiryDate >= today);

            if (product == null)
                return NotFound();

            ViewBag.PricingOptions = _pricingCalculator.Options;
            return View(product);
        }
    }
}
