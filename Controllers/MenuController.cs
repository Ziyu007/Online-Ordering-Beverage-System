using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Models;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;

public class MenuController : Controller
{
    private readonly DB _context;

    public MenuController(DB context)
    {
        _context = context;
    }
    // GET: /Menu
    public async Task<IActionResult> Index()
    {
        // ✅ FIXED: Include ALL products (both Available AND OutOfStock)
        var products = await _context.Products
            .Include(p => p.Category)
            .Where(p => !p.Category.CategoryName.ToLower().Contains("topping"))
            .ToListAsync();

        // Get all distinct categories that have products (excluding toppings)
        var categories = await _context.Category
            .Where(c => !c.CategoryName.ToLower().Contains("topping"))
            .OrderBy(c => c.CategoryName)
            .ToListAsync();

        // Get all distinct badges from products (excluding toppings)
        var badges = await _context.Products
            .Include(p => p.Category)
            .Where(p => p.Badge != null && !p.Category.CategoryName.ToLower().Contains("topping"))
            .Select(p => p.Badge)
            .Distinct()
            .ToListAsync();

        ViewBag.Products = products;
        ViewBag.Categories = categories;
        ViewBag.Badges = badges;
        return View();
    }

    // GET: /Menu/GetProducts (for AJAX filtering with pagination)
    [HttpGet]
    public async Task<IActionResult> GetProducts(
        string search = "",
        decimal minPrice = 0,
        decimal maxPrice = 50,
        string category = "all",
        string badge = "all",
        string sort = "default",
        int page = 1,
        int pageSize = 8)
    {
        try
        {
            // ✅ FIXED: Include ALL products (both Available AND OutOfStock)
            var query = _context.Products
                .Include(p => p.Category)
                .Where(p => !p.Category.CategoryName.ToLower().Contains("topping"));

            // Apply filters
            if (!string.IsNullOrEmpty(search))
            {
                search = search.ToLower();
                query = query.Where(p => p.ProductName.ToLower().Contains(search) ||
                                        (p.Description != null && p.Description.ToLower().Contains(search)));
            }

            if (minPrice > 0)
                query = query.Where(p => p.Price >= minPrice);

            if (maxPrice < 50)
                query = query.Where(p => p.Price <= maxPrice);

            if (category != "all")
            {
                category = category.ToLower();
                query = query.Where(p => p.Category.CategoryName.ToLower() == category);
            }

            if (badge != "all")
            {
                ProductBadge? badgeEnum = ConvertFilterStringToBadge(badge);
                if (badgeEnum.HasValue)
                {
                    query = query.Where(p => p.Badge == badgeEnum.Value);
                }
            }

            // ✅ CRITICAL: Get products into memory first before complex sorting
            var allProducts = await query.ToListAsync();

            // ✅ Apply sorting WITH out-of-stock items moved to end
            IEnumerable<Product> sortedProducts;

            switch (sort)
            {
                case "price-asc":
                    sortedProducts = allProducts
                        .OrderBy(p => p.StockQuantity <= 0 || p.ProductStatus == ProductStatus.OutOfStock) // In-stock first
                        .ThenBy(p => p.Price);
                    break;
                case "price-desc":
                    sortedProducts = allProducts
                        .OrderBy(p => p.StockQuantity <= 0 || p.ProductStatus == ProductStatus.OutOfStock) // In-stock first
                        .ThenByDescending(p => p.Price);
                    break;
                case "name-asc":
                    sortedProducts = allProducts
                        .OrderBy(p => p.StockQuantity <= 0 || p.ProductStatus == ProductStatus.OutOfStock) // In-stock first
                        .ThenBy(p => p.ProductName);
                    break;
                case "name-desc":
                    sortedProducts = allProducts
                        .OrderBy(p => p.StockQuantity <= 0 || p.ProductStatus == ProductStatus.OutOfStock) // In-stock first
                        .ThenByDescending(p => p.ProductName);
                    break;
                default:
                    // ✅ DEFAULT: In-stock first, then alphabetically
                    sortedProducts = allProducts
                        .OrderBy(p => p.StockQuantity <= 0 || p.ProductStatus == ProductStatus.OutOfStock) // In-stock first
                        .ThenBy(p => p.ProductName);
                    break;
            }

            // GET TOTAL COUNT BEFORE PAGINATION
            var totalProducts = sortedProducts.Count();
            var totalPages = (int)Math.Ceiling(totalProducts / (double)pageSize);

            if (totalProducts == 0)
            {
                return Json(new
                {
                    success = true,
                    products = new List<object>(),
                    pagination = new
                    {
                        currentPage = 1,
                        totalPages = 0,
                        totalProducts = 0,
                        pageSize = pageSize,
                        hasNextPage = false,
                        hasPreviousPage = false
                    }
                });
            }

            if (page > totalPages)
            {
                page = totalPages;
            }
            if (page < 1)
            {
                page = 1;
            }

            // ✅ APPLY PAGINATION
            var products = sortedProducts
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            // ✅ Map to response object
            var productData = products.Select(p => new
            {
                id = p.ProductID,
                name = p.ProductName,
                description = p.Description,
                price = p.Price,
                category = p.Category.CategoryName,
                image = p.Image,
                badge = p.Badge.ToString(),
                stockQuantity = p.StockQuantity,
                productStatus = p.ProductStatus.ToString(),
                productStatusEnum = p.ProductStatus,
                isOutOfStock = p.StockQuantity <= 0 || p.ProductStatus == ProductStatus.OutOfStock
            }).ToList();

            // ✅ DEBUG: Log out-of-stock products
            var outOfStockCount = productData.Count(p => p.isOutOfStock);
            var inStockCount = productData.Count(p => !p.isOutOfStock);
            Console.WriteLine($"📦 Page {page}: {inStockCount} in-stock, {outOfStockCount} out-of-stock");

            foreach (var p in productData.Where(p => p.isOutOfStock))
            {
                Console.WriteLine($"❌ Out of stock: {p.name} (Stock: {p.stockQuantity}, Status: {p.productStatus})");
            }

            var finalProducts = productData.Select(p => new
            {
                p.id,
                p.name,
                p.description,
                p.price,
                p.category,
                p.image,
                p.badge,
                p.stockQuantity,
                p.productStatus,
                p.isOutOfStock
            }).ToList();

            // RETURN PAGINATION INFO
            return Json(new
            {
                success = true,
                products = finalProducts,
                pagination = new
                {
                    currentPage = page,
                    totalPages = totalPages,
                    totalProducts = totalProducts,
                    pageSize = pageSize,
                    hasNextPage = page < totalPages,
                    hasPreviousPage = page > 1
                }
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Error in GetProducts: {ex.Message}");
            Console.WriteLine($"Stack trace: {ex.StackTrace}");
            return Json(new
            {
                success = false,
                message = ex.Message,
                pagination = new
                {
                    currentPage = 1,
                    totalPages = 0,
                    totalProducts = 0,
                    pageSize = pageSize,
                    hasNextPage = false,
                    hasPreviousPage = false
                }
            });
        }
    }

    // GET: /Menu/CheckStock?productId=PRD0000001
    [HttpGet]
    public async Task<IActionResult> CheckStock(string productId)
    {
        try
        {
            var product = await _context.Products
                .FirstOrDefaultAsync(p => p.ProductID == productId);

            if (product == null)
            {
                return Json(new
                {
                    inStock = false,
                    stockQuantity = 0,
                    message = "Product not found"
                });
            }

            bool isInStock = product.StockQuantity > 0 && product.ProductStatus != ProductStatus.OutOfStock;

            return Json(new
            {
                inStock = isInStock,
                stockQuantity = product.StockQuantity,
                productStatus = product.ProductStatus.ToString(),
                productName = product.ProductName
            });
        }
        catch (Exception ex)
        {
            return Json(new
            {
                inStock = false,
                stockQuantity = 0,
                message = ex.Message
            });
        }
    }

    // GET: /Menu/CustomizeDrink/{id}
    public IActionResult CustomizeDrink(string id)
    {
        // Get drink details
        var product = _context.Products
            .Include(p => p.Category)
            .FirstOrDefault(p => p.ProductID == id);

        if (product == null)
            return NotFound();

        bool isOutOfStock = product.StockQuantity <= 0 || product.ProductStatus == ProductStatus.OutOfStock;

        if (isOutOfStock)
        {
            TempData["Error"] = "Sorry, this product is currently out of stock.";
            return RedirectToAction("Index");
        }

        // Get toppings from database - Check by category name and stock
        var toppings = _context.Products
            .Include(p => p.Category)
            .Where(p => p.Category.CategoryName.ToLower().Contains("topping") &&
                        p.StockQuantity > 0 &&
                        p.ProductStatus != ProductStatus.OutOfStock)
            .OrderBy(p => p.ProductName)
            .ToList();

        ViewBag.Toppings = toppings;

        return View(product);
    }

    // Helper method to convert string to ProductBadge enum
    private ProductBadge? ConvertStringToBadgeEnum(string badge)
    {
        return badge.ToLower() switch
        {
            "new" => ProductBadge.New,
            "popular" => ProductBadge.BestSeller,
            "bestseller" => ProductBadge.BestSeller,
            "best seller" => ProductBadge.BestSeller,
            "seasonal" => ProductBadge.Seasonal,
            "limited" => ProductBadge.Limited,
            "low caffeine" => ProductBadge.LowCaffeine,
            "medium caffeine" => ProductBadge.MediumCaffeine,
            "high caffeine" => ProductBadge.HighCaffeine,
            _ => null
        };
    }

    // Helper method for badge filter conversion
    private ProductBadge? ConvertFilterStringToBadge(string filter)
    {
        return filter.ToLower() switch
        {
            "new" or "new arrivals" => ProductBadge.New,
            "bestseller" or "bestsellers" or "popular" => ProductBadge.BestSeller,
            "limited" or "limited edition" => ProductBadge.Limited,
            "seasonal" => ProductBadge.Seasonal,
            "low caffeine" or "lowcaffeine" => ProductBadge.LowCaffeine,
            "medium caffeine" or "mediumcaffeine" => ProductBadge.MediumCaffeine,
            "high caffeine" or "highcaffeine" => ProductBadge.HighCaffeine,
            _ => null
        };
    }
}