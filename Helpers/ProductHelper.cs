using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Mini_Project.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Mini_Project.Helpers
{
    // Add these supporting classes INSIDE the namespace
    public class ProductStats
    {
        public int Total { get; set; }
        public int Available { get; set; }
        public int OutOfStock { get; set; }
        public int LowStock { get; set; }
        public int HealthyStock { get; set; }
    }

    public class ProductDropdownData
    {
        public List<Category> Categories { get; set; }
        public List<Product> Toppings { get; set; }
        public Array Badges { get; set; }
    }

    public class ProductHelper
    {
        private readonly DB _context;
        private readonly IWebHostEnvironment _env;

        public ProductHelper(DB context, IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        // ============================================
        // PRODUCT VALIDATION
        // ============================================

        public async Task<(bool isValid, string? errorMessage)> ValidateProductNameAsync(
            string productName,
            string? excludeProductId = null)
        {
            try
            {
                bool exists;

                if (!string.IsNullOrEmpty(excludeProductId))
                {
                    exists = await _context.Products
                        .AnyAsync(p => p.ProductName.ToLower() == productName.ToLower()
                            && p.ProductID != excludeProductId);
                }
                else
                {
                    exists = await _context.Products
                        .AnyAsync(p => p.ProductName.ToLower() == productName.ToLower());
                }

                return (!exists, exists ? $"Product name '{productName}' already exists." : null);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ValidateProductName error: {ex.Message}");
                return (false, "Error validating product name.");
            }
        }

        public (bool isValid, string errorMessage) ValidateProductData(
            string productName,
            string categoryId,
            decimal price,
            int stockQuantity,
            IFormFile? imageFile = null)
        {
            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(productName))
                errors.Add("Product Name is required.");
            else if (productName.Length > 100)
                errors.Add("Product Name cannot exceed 100 characters.");

            if (string.IsNullOrWhiteSpace(categoryId))
                errors.Add("Category is required.");

            if (price <= 0)
                errors.Add("Price must be greater than 0.");
            else if (price > 10000)
                errors.Add("Price cannot exceed RM 10,000.");

            if (stockQuantity < 0)
                errors.Add("Stock cannot be negative.");
            else if (stockQuantity > 10000)
                errors.Add("Stock cannot exceed 10,000 units.");

            return (!errors.Any(), errors.Any() ? string.Join(" ", errors) : string.Empty);
        }

        // ============================================
        // IMAGE HANDLING
        // ============================================

        public async Task<string?> SaveProductImageAsync(IFormFile? imageFile)
        {
            try
            {
                Console.WriteLine($"=== SaveProductImageAsync START ===");

                if (imageFile == null)
                {
                    Console.WriteLine("❌ ERROR: ImageFile parameter is null");
                    return null;
                }

                Console.WriteLine($"✅ ImageFile received:");
                Console.WriteLine($"  - Name: {imageFile.Name}");
                Console.WriteLine($"  - FileName: {imageFile.FileName}");
                Console.WriteLine($"  - Length: {imageFile.Length} bytes");
                Console.WriteLine($"  - ContentType: {imageFile.ContentType}");

                if (imageFile.Length == 0)
                {
                    Console.WriteLine("❌ ERROR: File length is 0 bytes");
                    return null;
                }

                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png" };
                var extension = Path.GetExtension(imageFile.FileName)?.ToLowerInvariant();

                if (string.IsNullOrEmpty(extension))
                {
                    Console.WriteLine($"❌ ERROR: No file extension");
                    return null;
                }

                Console.WriteLine($"File extension: {extension}");

                if (!allowedExtensions.Contains(extension))
                {
                    Console.WriteLine($"❌ ERROR: Invalid file extension: {extension}");
                    return null;
                }

                if (imageFile.Length > 5 * 1024 * 1024)
                {
                    Console.WriteLine($"❌ ERROR: File too large: {imageFile.Length} bytes");
                    return null;
                }

                // Get wwwroot path
                var webRootPath = _env.WebRootPath;
                Console.WriteLine($"WebRootPath: {webRootPath}");

                if (string.IsNullOrEmpty(webRootPath))
                {
                    Console.WriteLine("⚠️ WARNING: WebRootPath is null or empty!");
                    webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                    Console.WriteLine($"Using fallback path: {webRootPath}");
                }

                // Check if wwwroot exists
                if (!Directory.Exists(webRootPath))
                {
                    Console.WriteLine($"❌ ERROR: wwwroot directory doesn't exist at: {webRootPath}");
                    return null;
                }

                // Create images/products directory if it doesn't exist
                var uploadsFolder = Path.Combine(webRootPath, "images", "products");
                Console.WriteLine($"Uploads folder: {uploadsFolder}");

                if (!Directory.Exists(uploadsFolder))
                {
                    Console.WriteLine($"Creating directory: {uploadsFolder}");
                    try
                    {
                        Directory.CreateDirectory(uploadsFolder);
                        Console.WriteLine($"✅ Directory created successfully");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"❌ ERROR creating directory: {ex.Message}");
                        return null;
                    }
                }

                // Generate unique filename
                var uniqueFileName = $"{Guid.NewGuid()}{extension}";
                var filePath = Path.Combine(uploadsFolder, uniqueFileName);
                Console.WriteLine($"Full file path: {filePath}");

                // Save the file
                try
                {
                    Console.WriteLine("Starting file save...");
                    using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        await imageFile.CopyToAsync(stream);
                        Console.WriteLine($"✅ File copied to stream, position: {stream.Position}");
                    }

                    // Verify the file exists
                    if (File.Exists(filePath))
                    {
                        var fileInfo = new FileInfo(filePath);
                        Console.WriteLine($"✅ File verification: Exists=True, Size={fileInfo.Length} bytes");
                    }
                    else
                    {
                        Console.WriteLine("❌ ERROR: File doesn't exist after save!");
                        return null;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ ERROR saving file: {ex.Message}");
                    Console.WriteLine($"StackTrace: {ex.StackTrace}");
                    return null;
                }

                // Return relative path
                var returnPath = $"/images/products/{uniqueFileName}";
                Console.WriteLine($"✅ Returning path: {returnPath}");
                Console.WriteLine($"=== SaveProductImageAsync END ===");
                return returnPath;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ SaveProductImageAsync ERROR: {ex.Message}");
                Console.WriteLine($"StackTrace: {ex.StackTrace}");
                return null;
            }
        }

        public async Task<bool> DeleteProductImageAsync(string? imagePath)
        {
            try
            {
                if (string.IsNullOrEmpty(imagePath) ||
                    imagePath.Equals("/images/products/default-product.png", StringComparison.OrdinalIgnoreCase))
                    return true;

                var fullPath = Path.Combine(_env.WebRootPath, imagePath.TrimStart('/'));
                if (System.IO.File.Exists(fullPath))
                {
                    await Task.Run(() => System.IO.File.Delete(fullPath));
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DeleteProductImage Error: {ex.Message}");
                return false;
            }
        }

        // ============================================
        // PRODUCT QUERIES
        // ============================================

        public IQueryable<Product> ApplyProductFilters(
            IQueryable<Product> query,
            string? search,
            string? category,
            string? stock)
        {
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();
                query = query.Where(p =>
                    p.ProductName.Contains(search) ||
                    (p.Description != null && p.Description.Contains(search)) ||
                    p.ProductID.Contains(search));
            }

            if (!string.IsNullOrEmpty(category) && category != "all")
            {
                query = query.Where(p => p.CategoryID == category);
            }

            if (!string.IsNullOrEmpty(stock) && stock != "all")
            {
                switch (stock)
                {
                    case "low":
                        query = query.Where(p => p.StockQuantity > 0 && p.StockQuantity < 10);
                        break;
                    case "out":
                        query = query.Where(p => p.StockQuantity == 0);
                        break;
                    case "healthy":
                        query = query.Where(p => p.StockQuantity >= 10);
                        break;
                }
            }

            return query;
        }

        public async Task<Product?> GetProductWithDetailsAsync(string productId)
        {
            return await _context.Products
                .Include(p => p.Category)
                .Include(p => p.OrderedItems)
                    .ThenInclude(oi => oi.Order)
                .FirstOrDefaultAsync(p => p.ProductID == productId);
        }

        // ============================================
        // PRODUCT STATISTICS
        // ============================================

        public async Task<ProductStats> CalculateProductStatsAsync(
            string? search = "",
            string? category = "all",
            string? stock = "all")
        {
            var query = _context.Products
                .Include(p => p.Category)
                .AsQueryable();

            query = ApplyProductFilters(query, search, category, stock);
            var products = await query.ToListAsync();

            return new ProductStats
            {
                Total = products.Count,
                Available = products.Count(p => p.ProductStatus == ProductStatus.Available),
                OutOfStock = products.Count(p => p.StockQuantity == 0),
                LowStock = products.Count(p => p.StockQuantity > 0 && p.StockQuantity < 10),
                HealthyStock = products.Count(p => p.StockQuantity >= 10)
            };
        }

        // ============================================
        // STOCK TRANSACTIONS
        // ============================================

        public async Task CreateInitialStockTransactionAsync(Product product, string? adminId)
        {
            try
            {
                if (string.IsNullOrEmpty(adminId) || product.StockQuantity <= 0)
                    return;

                var transaction = new InventoryTransaction
                {
                    ProductID = product.ProductID,
                    AdminID = adminId,
                    TransactionDate = DateTime.Now.Date,
                    TransactionTime = DateTime.Now.TimeOfDay,
                    Type = TransactionType.Incoming,
                    Quantity = product.StockQuantity,
                    Name = "Initial Stock",
                    Description = $"Initial stock for new product: {product.ProductName}"
                };

                _context.InventoryTransactions.Add(transaction);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CreateInitialStockTransaction Error: {ex.Message}");
            }
        }

        public async Task LogStockChangeTransactionAsync(
            Product product,
            int oldStock,
            int newStock,
            string? adminId)
        {
            try
            {
                if (oldStock == newStock) return;

                var transactionType = newStock > oldStock ? TransactionType.Incoming : TransactionType.Outgoing;
                var quantity = Math.Abs(newStock - oldStock);

                var transaction = new InventoryTransaction
                {
                    ProductID = product.ProductID,
                    AdminID = adminId,
                    TransactionDate = DateTime.Now.Date,
                    TransactionTime = DateTime.Now.TimeOfDay,
                    Type = transactionType,
                    Quantity = quantity,
                    Name = "Stock Update",
                    Description = $"Stock changed from {oldStock} to {newStock} for product: {product.ProductName}"
                };

                _context.InventoryTransactions.Add(transaction);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"LogStockChangeTransaction Error: {ex.Message}");
            }
        }

        // ============================================
        // DROPDOWN DATA
        // ============================================

        public async Task<ProductDropdownData> GetProductDropdownDataAsync()
        {
            var categories = await _context.Category
                .OrderBy(c => c.CategoryName)
                .ToListAsync();

            var toppings = await _context.Products
                .Include(p => p.Category)
                .Where(p => p.Category != null && (
                    p.Category.CategoryName.ToLower().Contains("topping") ||
                    p.Category.CategoryName.ToLower().Contains("add-on") ||
                    p.Category.CategoryName.ToLower().Contains("extra")))
                .Where(p => p.ProductStatus == ProductStatus.Available)
                .OrderBy(p => p.ProductName)
                .ToListAsync();

            return new ProductDropdownData
            {
                Categories = categories,
                Toppings = toppings,
                Badges = Enum.GetValues(typeof(ProductBadge))
            };
        }
    }
}