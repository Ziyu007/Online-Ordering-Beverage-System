using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Mini_Project.Controllers
{
    public class HomeController : Controller
    {
        private readonly DB _context;

        public HomeController(DB context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var userRole = HttpContext.Session.GetString("UserRole");

            // Redirect only staff and admin
            if (userRole == "Administrator")
                return RedirectToAction("Dashboard", "Admin");

            if (userRole == "Staff")
                return RedirectToAction("Dashboard", "Staff");

            // Calculate hot selling products based on actual sales data
            var hotSellingProducts = await GetHotSellingProducts(8); // Get top 8 hot sellers

            ViewBag.Products = hotSellingProducts;
            ViewBag.UserId = HttpContext.Session.GetInt32("UserId");
            ViewBag.UserRole = userRole;

            return View();
        }

        // Helper method to calculate hot selling products
        private async Task<List<Product>> GetHotSellingProducts(int count)
        {
            var thirtyDaysAgo = DateTime.Now.AddDays(-30);

            // Define categories to exclude (toppings/add-ons)
            var excludedCategoryNames = new List<string>
            {
                "Toppings",
                "Topping"
            };

            // Get order items from completed orders in the last 30 days
            // Exclude products from topping-related categories
            var recentSales = await _context.OrderedItem
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                    .ThenInclude(p => p.Category)  // Include Category navigation
                .Where(oi => oi.Order.OrderStatus == OrderStatus.Completed &&
                            oi.Order.OrderDate >= thirtyDaysAgo &&
                            oi.Product.ProductStatus == ProductStatus.Available &&
                            oi.Product.StockQuantity > 0 &&
                            !excludedCategoryNames.Contains(oi.Product.Category.CategoryName))  // Exclude topping categories
                .GroupBy(oi => oi.ProductID)
                .Select(g => new
                {
                    ProductId = g.Key,
                    TotalSold = g.Sum(oi => oi.Quantity),
                    Product = g.First().Product
                })
                .OrderByDescending(x => x.TotalSold)
                .Take(count)
                .ToListAsync();

            // If we don't have enough recent sales data, fall back to best sellers
            if (recentSales.Count < count)
            {
                var bestSellers = await _context.Products
                    .Include(p => p.Category)  // Include Category navigation
                    .Where(p => p.ProductStatus == ProductStatus.Available &&
                               p.StockQuantity > 0 &&
                               p.Badge == ProductBadge.BestSeller &&
                               !excludedCategoryNames.Contains(p.Category.CategoryName))  // Exclude topping categories
                    .OrderBy(p => p.ProductName)
                    .Take(count - recentSales.Count)
                    .ToListAsync();

                // Combine both lists, removing duplicates
                var productIds = recentSales.Select(rs => rs.ProductId).ToHashSet();
                var additionalProducts = bestSellers.Where(p => !productIds.Contains(p.ProductID));

                var allProducts = recentSales.Select(rs => rs.Product)
                    .Concat(additionalProducts)
                    .Take(count)
                    .ToList();

                return allProducts;
            }

            return recentSales.Select(rs => rs.Product).ToList();
        }

        public IActionResult About()
        {
            ViewBag.Message = "About Beverage Ordering System";
            return View();
        }

        public IActionResult Contact()
        {
            ViewBag.Message = "Contact Us";
            return View();
        }

        public IActionResult Menu()
        {
            return RedirectToAction("Index", "Menu");
        }

        public IActionResult OrderHistory()
        {
            return View();
        }

        public IActionResult OrderTracking(string orderNumber)
        {
            return View();
        }
    }
}