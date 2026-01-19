using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Models;
using Mini_Project.ViewModels;
using Mini_Project.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace Mini_Project.Controllers
{
    [Route("ProductManagement")] // Add this route prefix for the entire controller
    public class ProductManagementController : BaseAuthController
    {
        private readonly DB _context;
        private readonly IWebHostEnvironment _env;
        private readonly ProductHelper _productHelper;
        private readonly ILogger<ProductManagementController> _logger;

        public ProductManagementController(
            DB context,
            IWebHostEnvironment env,
            ILogger<ProductManagementController> logger)
        {
            _context = context;
            _env = env;
            _logger = logger;
            _productHelper = new ProductHelper(context, env);
            // Set multiple allowed roles
            AllowedRoles = new List<string> { "Administrator", "Staff" };
        }

        // ============================================
        // PRODUCT LISTING (WITH FILTERS)
        // ============================================

        [HttpGet("Products")] // This matches the URL structure
        public async Task<IActionResult> Products(
            string search = "",
            string category = "all",
            string stock = "all",
            int page = 1,
            int pageSize = 20,
            string highlightId = null,
            string viewMode = "list")
        {
            try
            {
                var query = _context.Products
                    .Include(p => p.Category)
                    .AsQueryable();

                query = _productHelper.ApplyProductFilters(query, search, category, stock);

                int totalCount = await query.CountAsync();
                if (page <= 0) page = 1;
                int skip = (page - 1) * pageSize;

                var items = await query
                    .OrderBy(p => p.ProductName)
                    .Skip(skip)
                    .Take(pageSize)
                    .ToListAsync();

                // Get stats
                var stats = await _productHelper.CalculateProductStatsAsync(search, category, stock);
                ViewBag.ProductStats = stats;

                var vm = new ProductIndexVM
                {
                    Items = items,
                    SearchTerm = search,
                    CategoryId = category,
                    StockFilter = stock,
                    Page = page,
                    PageSize = pageSize,
                    TotalCount = totalCount,
                    ViewMode = viewMode
                };

                ViewBag.Categories = await _context.Category
                    .OrderBy(c => c.CategoryName)
                    .ToListAsync();
                ViewBag.HighlightId = highlightId;

                return View("~/Views/ProductManagement/Products.cshtml", vm);
            }
            catch (Exception ex)
            {
                TempData["FormErrors"] = $"❌ Error loading products: {ex.Message}";
                return View("~/Views/ProductManagement/Products.cshtml", new ProductIndexVM());
            }
        }

        // ============================================
        // CREATE PRODUCT - GET (SHOW FORM)
        // ============================================

        [HttpGet("CreateProduct")] // Consistent with other routes
        public async Task<IActionResult> CreateProduct()
        {
            _logger.LogInformation("=== GET CreateProduct called ===");

            try
            {
                await PopulateViewDataAsync();

                return View("~/Views/ProductManagement/CreateProduct.cshtml", new ProductCreateViewModel
                {
                    StockQuantity = 0,
                    Price = 0,
                    Badge = ProductBadge.New
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading CreateProduct form");
                TempData["FormErrors"] = $"❌ Error loading form: {ex.Message}";
                return RedirectToAction("Products");
            }
        }

        // ============================================
        // CREATE PRODUCT - POST (FIXED VERSION)
        // ============================================

        [HttpPost("CreateProduct")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateProduct([FromForm] ProductCreateViewModel model)
        {
            _logger.LogInformation("=== POST CreateProduct called ===");
            _logger.LogInformation($"ProductName: {model?.ProductName}, Price: {model?.Price}, CategoryID: {model?.CategoryID}");

            try
            {
                // 1. MANUAL VALIDATION
                if (model == null)
                {
                    TempData["FormErrors"] = "Form data is empty.";
                    await PopulateViewDataAsync();
                    return View("~/Views/ProductManagement/CreateProduct.cshtml", new ProductCreateViewModel());
                }

                var validationErrors = new List<string>();

                if (string.IsNullOrWhiteSpace(model.ProductName))
                    validationErrors.Add("Product Name is required.");

                if (model.Price <= 0)
                    validationErrors.Add("Price must be greater than 0.");

                if (string.IsNullOrWhiteSpace(model.CategoryID))
                    validationErrors.Add("Category is required.");

                if (string.IsNullOrWhiteSpace(model.Recipe))
                    validationErrors.Add("Recipe is required.");

                // ADD CHARACTER LIMIT VALIDATION
                if (!string.IsNullOrEmpty(model.Description) && model.Description.Length > 500)
                    validationErrors.Add("Description cannot exceed 500 characters.");

                if (!string.IsNullOrEmpty(model.Recipe) && model.Recipe.Length > 500)
                    validationErrors.Add("Recipe cannot exceed 500 characters.");

                // Check if image is uploaded
                if (model.ImageFile == null || model.ImageFile.Length == 0)
                {
                    validationErrors.Add("Please upload a product image.");
                }
                else
                {
                    // Validate file type
                    var allowedTypes = new[] { "image/jpeg", "image/jpg", "image/png" };
                    if (!allowedTypes.Contains(model.ImageFile.ContentType))
                    {
                        validationErrors.Add("Only JPG, JPEG, and PNG files are allowed.");
                    }

                    // Validate file size (5MB max)
                    if (model.ImageFile.Length > 5 * 1024 * 1024)
                    {
                        validationErrors.Add("Image file size should be less than 5MB.");
                    }
                }

                if (validationErrors.Any())
                {
                    TempData["FormErrors"] = string.Join(" ", validationErrors);
                    await PopulateViewDataAsync();
                    return View("~/Views/ProductManagement/CreateProduct.cshtml", model);
                }

                // 2. GET CATEGORY
                var category = await _context.Category
                    .FirstOrDefaultAsync(c => c.CategoryID == model.CategoryID);

                if (category == null)
                {
                    TempData["FormErrors"] = "Selected category does not exist.";
                    await PopulateViewDataAsync();
                    return View("~/Views/ProductManagement/CreateProduct.cshtml", model);
                }

                // 3. FIRST, GENERATE A PROPER ID BEFORE CREATING THE PRODUCT
                string productId = await GenerateManualProductIdAsync();
                _logger.LogInformation($"Generated ProductID: {productId}");

                // 4. HANDLE IMAGE FIRST (if exists)
                string imagePath = "/images/products/default-product.png";
                if (model.ImageFile != null && model.ImageFile.Length > 0)
                {
                    try
                    {
                        imagePath = await _productHelper.SaveProductImageAsync(model.ImageFile);
                        _logger.LogInformation($"✅ Image saved: {imagePath}");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Image upload failed, using default image.");
                        // Continue with default image
                    }
                }

                // 5. CREATE PRODUCT WITH PROPER ID
                var product = new Product
                {
                    ProductID = productId, // Use the generated ID
                    ProductName = model.ProductName.Trim(),
                    CategoryID = category.CategoryID,
                    Price = model.Price,
                    Description = (model.Description?.Trim() ?? "").Length > 500 ?
                        model.Description?.Trim().Substring(0, 500) ?? "" :
                        model.Description?.Trim() ?? "",
                    Recipe = (model.Recipe.Trim()).Length > 500 ?
                        model.Recipe.Trim().Substring(0, 500) :
                        model.Recipe.Trim(),
                    StockQuantity = model.StockQuantity,
                    Badge = model.Badge,
                    Image = imagePath, // Use the saved image path or default
                    ProductStatus = model.StockQuantity > 0 ? ProductStatus.Available : ProductStatus.OutOfStock
                };

                _logger.LogInformation($"Creating product: {product.ProductName}, ID: {product.ProductID}");

                // 6. ADD AND SAVE - DB.cs SHOULD NOT CHANGE THE ID SINCE WE ALREADY SET IT
                _context.Products.Add(product);

                try
                {
                    await _context.SaveChangesAsync();
                    _logger.LogInformation($"✅ SaveChangesAsync succeeded! ProductID: {product.ProductID}");
                }
                catch (DbUpdateException dbEx)
                {
                    _logger.LogError(dbEx, "❌ Database error while saving product");

                    // Check if it's a duplicate key error
                    if (dbEx.InnerException?.Message?.Contains("PRIMARY KEY") == true ||
                        dbEx.InnerException?.Message?.Contains("duplicate key") == true)
                    {
                        // Try with a new ID
                        string newId = await GenerateManualProductIdAsync();
                        _logger.LogInformation($"Trying with new ID: {newId}");

                        // Clear the context and try again
                        _context.ChangeTracker.Clear();

                        product.ProductID = newId;
                        _context.Products.Add(product);

                        try
                        {
                            await _context.SaveChangesAsync();
                            _logger.LogInformation($"✅ Retry with new ID succeeded! ProductID: {product.ProductID}");
                        }
                        catch (Exception retryEx)
                        {
                            _logger.LogError(retryEx, "❌ Retry also failed!");
                            TempData["FormErrors"] = $"Database error: {retryEx.Message}";
                            await PopulateViewDataAsync();
                            return View("~/Views/ProductManagement/CreateProduct.cshtml", model);
                        }
                    }
                    else
                    {
                        TempData["FormErrors"] = $"Database error: {dbEx.Message}";
                        await PopulateViewDataAsync();
                        return View("~/Views/ProductManagement/CreateProduct.cshtml", model);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ Error saving product");
                    TempData["FormErrors"] = $"Error: {ex.Message}";
                    await PopulateViewDataAsync();
                    return View("~/Views/ProductManagement/CreateProduct.cshtml", model);
                }

                // 7. CREATE INVENTORY TRANSACTION FOR INITIAL STOCK
                if (model.StockQuantity > 0)
                {
                    try
                    {
                        var adminId = HttpContext.Session.GetString("UserId") ?? "SYSTEM";
                        var inventoryTransaction = new InventoryTransaction
                        {
                            ProductID = product.ProductID,
                            AdminID = adminId,
                            TransactionDate = DateTime.Today,
                            TransactionTime = DateTime.Now.TimeOfDay,
                            Type = TransactionType.Incoming,
                            Quantity = model.StockQuantity,
                            Name = "Initial Stock - Product Creation",
                            Description = $"Initial stock of {model.StockQuantity} units added during product creation"
                        };

                        _context.InventoryTransactions.Add(inventoryTransaction);
                        await _context.SaveChangesAsync();
                        _logger.LogInformation($"✅ Inventory transaction created for initial stock");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to create inventory transaction, but product was created.");
                        // Don't fail the whole operation if inventory transaction fails
                    }
                }

                _logger.LogInformation($"✅ Product '{product.ProductName}' created with ID: {product.ProductID}");
                TempData["Success"] = $"✅ Product '{product.ProductName}' created! (ID: {product.ProductID})";
                return RedirectToAction("Products", new { highlightId = product.ProductID });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error in CreateProduct");
                TempData["FormErrors"] = $"Error: {ex.Message}";
                await PopulateViewDataAsync();
                return View("~/Views/ProductManagement/CreateProduct.cshtml", model ?? new ProductCreateViewModel());
            }
        }

        // ============================================
        // EDIT PRODUCT - GET (SHOW EDIT FORM)
        // ============================================

        [HttpGet("EditProduct/{id}")] // Consistent route pattern
        public async Task<IActionResult> EditProduct(string id)
        {
            try
            {
                _logger.LogInformation($"=== GET EditProduct called for ID: {id} ===");

                var product = await _productHelper.GetProductWithDetailsAsync(id);
                if (product == null)
                {
                    TempData["FormErrors"] = "❌ Product not found.";
                    return RedirectToAction("Products");
                }

                // Get category name
                string categoryName = "";
                if (product.Category != null)
                {
                    categoryName = product.Category.CategoryName;
                }
                else
                {
                    // Fallback: try to get category name from database
                    var category = await _context.Category
                        .FirstOrDefaultAsync(c => c.CategoryID == product.CategoryID);
                    categoryName = category?.CategoryName ?? "Unknown Category";
                }

                // Convert to ViewModel
                var model = new EditProductViewModel
                {
                    ProductID = product.ProductID,
                    ProductName = product.ProductName,
                    CategoryID = product.CategoryID,
                    CategoryName = categoryName,
                    Price = product.Price,
                    Description = product.Description,
                    Recipe = product.Recipe,
                    StockQuantity = product.StockQuantity,
                    Badge = product.Badge,
                    Image = product.Image
                };

                _logger.LogInformation($"Product found: {product.ProductID} - {product.ProductName}, Category: {categoryName}");

                // Populate dropdowns
                await PopulateViewDataAsync();

                return View("~/Views/ProductManagement/EditProduct.cshtml", model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error loading EditProduct for ID: {id}");
                TempData["FormErrors"] = $"❌ Error loading product: {ex.Message}";
                return RedirectToAction("Products");
            }
        }

        // ============================================
        // EDIT PRODUCT - POST (FIXED VERSION)
        // ============================================

        [HttpPost("EditProduct/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditProduct(string id, [FromForm] EditProductViewModel model)
        {
            try
            {
                _logger.LogInformation($"=== POST EditProduct called for ID: {id} ===");
                _logger.LogInformation($"Model: {model?.ProductID}, Category: {model?.CategoryID}, Name: {model?.ProductName}");

                if (model == null)
                {
                    TempData["FormErrors"] = "Form data is empty.";
                    await PopulateViewDataAsync();
                    return RedirectToAction("EditProduct", new { id });
                }

                if (id != model.ProductID)
                {
                    TempData["FormErrors"] = "❌ Product ID mismatch.";
                    return RedirectToAction("Products");
                }

                var product = await _productHelper.GetProductWithDetailsAsync(id);
                if (product == null)
                {
                    TempData["FormErrors"] = "❌ Product not found.";
                    return RedirectToAction("Products");
                }

                // VALIDATION
                var validationErrors = new List<string>();

                // 1. Required fields
                if (string.IsNullOrWhiteSpace(model.ProductName))
                    validationErrors.Add("Product Name is required.");

                if (string.IsNullOrWhiteSpace(model.CategoryID))
                {
                    validationErrors.Add("Category is required.");
                    _logger.LogWarning($"CategoryID is empty! Model CategoryID: {model.CategoryID}");
                }

                if (model.Price <= 0)
                    validationErrors.Add("Price must be greater than 0.");

                if (string.IsNullOrWhiteSpace(model.Recipe))
                    validationErrors.Add("Recipe instructions are required.");

                // 2. Character limits
                if (!string.IsNullOrEmpty(model.Description) && model.Description.Length > 500)
                    validationErrors.Add("Description cannot exceed 500 characters.");

                if (!string.IsNullOrEmpty(model.Recipe) && model.Recipe.Length > 500)
                    validationErrors.Add("Recipe instructions cannot exceed 500 characters.");

                // 3. Check if category exists
                var categoryExists = await _context.Category
                    .AnyAsync(c => c.CategoryID == model.CategoryID);

                _logger.LogInformation($"Checking category: {model.CategoryID}, Exists: {categoryExists}");

                if (!categoryExists && !string.IsNullOrWhiteSpace(model.CategoryID))
                {
                    validationErrors.Add($"Selected category '{model.CategoryID}' does not exist.");
                }

                if (validationErrors.Any())
                {
                    TempData["FormErrors"] = string.Join(" ", validationErrors);
                    await PopulateViewDataAsync();

                    // Get category name for display
                    var category = await _context.Category
                        .FirstOrDefaultAsync(c => c.CategoryID == model.CategoryID);

                    model.CategoryName = category?.CategoryName ?? "Unknown Category";
                    model.Image = product.Image;

                    return View("~/Views/ProductManagement/EditProduct.cshtml", model);
                }

                // 4. Validate name uniqueness (if changed)
                if (product.ProductName != model.ProductName)
                {
                    var nameCheck = await _productHelper.ValidateProductNameAsync(model.ProductName, id);
                    if (!nameCheck.isValid)
                    {
                        TempData["FormErrors"] = nameCheck.errorMessage;
                        await PopulateViewDataAsync();

                        var category = await _context.Category
                            .FirstOrDefaultAsync(c => c.CategoryID == model.CategoryID);

                        model.CategoryName = category?.CategoryName ?? "Unknown Category";
                        model.Image = product.Image;

                        return View("~/Views/ProductManagement/EditProduct.cshtml", model);
                    }
                }

                // Track stock changes
                int oldStock = product.StockQuantity;

                // Handle image
                if (model.ImageFile != null && model.ImageFile.Length > 0)
                {
                    var newImagePath = await _productHelper.SaveProductImageAsync(model.ImageFile);
                    if (!string.IsNullOrEmpty(newImagePath))
                    {
                        // Delete old image if it exists and is not empty
                        if (!string.IsNullOrEmpty(product.Image) &&
                            !product.Image.Contains("default-product.png"))
                        {
                            await _productHelper.DeleteProductImageAsync(product.Image);
                        }
                        product.Image = newImagePath;
                    }
                }

                // Update product with character limit enforcement
                product.ProductName = model.ProductName.Trim();
                product.CategoryID = model.CategoryID;
                product.Price = model.Price;
                product.Description = (model.Description?.Trim() ?? "").Length > 500 ?
                    model.Description?.Trim().Substring(0, 500) ?? "" :
                    model.Description?.Trim() ?? "";
                product.Recipe = (model.Recipe?.Trim() ?? "").Length > 500 ?
                    model.Recipe?.Trim().Substring(0, 500) ?? "" :
                    model.Recipe?.Trim() ?? "";
                product.StockQuantity = model.StockQuantity;
                product.Badge = model.Badge;
                product.ProductStatus = model.StockQuantity > 0 ? ProductStatus.Available : ProductStatus.OutOfStock;

                await _context.SaveChangesAsync();

                // Log stock change as inventory transaction
                if (oldStock != model.StockQuantity)
                {
                    var adminId = HttpContext.Session.GetString("UserId") ?? "SYSTEM";

                    // Calculate the quantity change
                    int quantityChange = Math.Abs(model.StockQuantity - oldStock);
                    var transactionType = model.StockQuantity > oldStock ? TransactionType.Incoming : TransactionType.Outgoing;

                    // Create inventory transaction for the stock change
                    var inventoryTransaction = new InventoryTransaction
                    {
                        ProductID = product.ProductID,
                        AdminID = adminId,
                        TransactionDate = DateTime.Today,
                        TransactionTime = DateTime.Now.TimeOfDay,
                        Type = transactionType,
                        Quantity = quantityChange,
                        Name = "Product Update - Stock Adjustment",
                        Description = $"Stock updated from {oldStock} to {model.StockQuantity} during product edit"
                    };

                    _context.InventoryTransactions.Add(inventoryTransaction);
                    await _context.SaveChangesAsync();
                }

                TempData["Success"] = $"✅ Product '{product.ProductName}' updated!";

                // ALWAYS redirect to Products page on successful update
                return RedirectToAction("Products", new { highlightId = product.ProductID });
            }
            catch (DbUpdateException dbEx)
            {
                _logger.LogError(dbEx, "Database error in EditProduct");
                TempData["FormErrors"] = $"❌ Database error: {dbEx.Message}";
                await PopulateViewDataAsync();

                // Return the submitted model instead of product
                if (model != null)
                {
                    var category = await _context.Category
                        .FirstOrDefaultAsync(c => c.CategoryID == model.CategoryID);

                    model.CategoryName = category?.CategoryName ?? "Unknown Category";
                    var product = await _productHelper.GetProductWithDetailsAsync(id);
                    model.Image = product?.Image ?? "/images/products/default-product.png";
                }

                return View("~/Views/ProductManagement/EditProduct.cshtml", model ?? new EditProductViewModel());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in EditProduct");
                TempData["FormErrors"] = $"❌ Error: {ex.Message}";
                await PopulateViewDataAsync();

                // Return the submitted model instead of product
                if (model != null)
                {
                    var category = await _context.Category
                        .FirstOrDefaultAsync(c => c.CategoryID == model.CategoryID);

                    model.CategoryName = category?.CategoryName ?? "Unknown Category";
                    var product = await _productHelper.GetProductWithDetailsAsync(id);
                    model.Image = product?.Image ?? "/images/products/default-product.png";
                }

                return View("~/Views/ProductManagement/EditProduct.cshtml", model ?? new EditProductViewModel());
            }
        }

        // ============================================
        // QUICK STOCK UPDATE
        // ============================================

        [HttpPost("QuickUpdateStock/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuickUpdateStock(string id, int newStock, string reason = "Quick Stock Update")
        {
            try
            {
                var product = await _context.Products.FindAsync(id);
                if (product == null)
                {
                    return Json(new { success = false, message = "Product not found." });
                }

                var oldStock = product.StockQuantity;

                if (newStock < 0)
                {
                    return Json(new { success = false, message = "Stock cannot be negative." });
                }

                // Calculate quantity change
                int quantityChange = Math.Abs(newStock - oldStock);
                var transactionType = newStock > oldStock ? TransactionType.Incoming : TransactionType.Outgoing;

                // Update product stock
                product.StockQuantity = newStock;
                product.ProductStatus = newStock > 0 ? ProductStatus.Available : ProductStatus.OutOfStock;

                // Get admin ID
                var adminId = HttpContext.Session.GetString("UserId") ?? "SYSTEM";

                // Create inventory transaction
                var inventoryTransaction = new InventoryTransaction
                {
                    ProductID = product.ProductID,
                    AdminID = adminId,
                    TransactionDate = DateTime.Today,
                    TransactionTime = DateTime.Now.TimeOfDay,
                    Type = transactionType,
                    Quantity = quantityChange,
                    Name = reason,
                    Description = $"Quick stock update: {oldStock} → {newStock}"
                };

                _context.InventoryTransactions.Add(inventoryTransaction);
                await _context.SaveChangesAsync();

                return Json(new
                {
                    success = true,
                    message = $"✅ Stock updated: {oldStock} → {newStock}",
                    currentStock = newStock,
                    status = product.ProductStatus.ToString()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in QuickUpdateStock");
                return Json(new { success = false, message = $"Error: {ex.Message}" });
            }
        }

        // ============================================
        // AJAX PARTIAL VIEWS FOR PRODUCTS
        // ============================================

        [HttpGet("ProductStatsPartial")]
        public async Task<IActionResult> ProductStatsPartial(
            string search = "",
            string category = "all",
            string stock = "all")
        {
            try
            {
                var stats = await _productHelper.CalculateProductStatsAsync(search, category, stock);
                ViewBag.Stats = stats;
                return PartialView("~/Views/ProductManagement/_ProductStatsPartial.cshtml");
            }
            catch
            {
                return PartialView("~/Views/ProductManagement/_ProductStatsPartial.cshtml");
            }
        }

        [HttpGet("ProductsTablePartial")]
        public async Task<IActionResult> ProductsTablePartial(
            string search = "",
            string category = "all",
            string stock = "all",
            string highlightId = null)
        {
            try
            {
                var query = _context.Products.Include(p => p.Category).AsQueryable();
                query = _productHelper.ApplyProductFilters(query, search, category, stock);

                var items = await query
                    .OrderBy(p => p.ProductName)
                    .ToListAsync();

                ViewBag.HighlightId = highlightId;
                return PartialView("~/Views/ProductManagement/_ProductsTablePartial.cshtml", items);
            }
            catch
            {
                return PartialView("~/Views/ProductManagement/_ProductsTablePartial.cshtml", new List<Product>());
            }
        }

        // ============================================
        // AJAX VALIDATION METHODS
        // ============================================

        [AcceptVerbs("GET", "POST")]
        [Route("ValidateProductName")]
        public async Task<IActionResult> ValidateProductName(string productName, string productID = null)
        {
            var result = await _productHelper.ValidateProductNameAsync(productName, productID);
            return Json(new
            {
                valid = result.isValid,
                message = result.errorMessage ?? string.Empty
            });
        }

        // ============================================
        // GET PRODUCT STOCK HISTORY (NEW METHOD)
        // ============================================

        [HttpGet("GetProductStockHistory/{id}")]
        public async Task<IActionResult> GetProductStockHistory(string id)
        {
            try
            {
                var transactions = await _context.InventoryTransactions
                    .Include(t => t.Administrator)
                    .Where(t => t.ProductID == id)
                    .OrderByDescending(t => t.TransactionDate)
                    .ThenByDescending(t => t.TransactionTime)
                    .Select(t => new
                    {
                        TransactionID = t.TransactionID,
                        Date = t.TransactionDate.ToString("yyyy-MM-dd"),
                        Time = t.TransactionTime.ToString(@"hh\:mm"),
                        Type = t.Type.ToString(),
                        Quantity = t.Quantity,
                        AdminName = t.Administrator != null ? t.Administrator.Name : "System",
                        Name = t.Name,
                        Description = t.Description
                    })
                    .ToListAsync();

                var product = await _context.Products
                    .Where(p => p.ProductID == id)
                    .Select(p => new
                    {
                        ProductName = p.ProductName,
                        CurrentStock = p.StockQuantity
                    })
                    .FirstOrDefaultAsync();

                return Json(new
                {
                    success = true,
                    product = product,
                    transactions = transactions,
                    count = transactions.Count
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting product stock history");
                return Json(new { success = false, message = ex.Message });
            }
        }

        // ============================================
        // HELPER METHODS
        // ============================================

        private async Task PopulateViewDataAsync()
        {
            try
            {
                ViewBag.Categories = await _context.Category
                    .OrderBy(c => c.CategoryName)
                    .ToListAsync();

                ViewBag.Badges = Enum.GetValues(typeof(ProductBadge));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in PopulateViewData");
                ViewBag.Categories = new List<Category>();
                ViewBag.Badges = Enum.GetValues(typeof(ProductBadge));
            }
        }

        private string GetModelStateErrors()
        {
            var errors = ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .ToList();

            return errors.Any() ? string.Join(" ", errors) : "Please correct the form errors.";
        }

        // ============================================
        // HELPER METHOD FOR MANUAL ID GENERATION (UPDATED)
        // ============================================

        private async Task<string> GenerateManualProductIdAsync()
        {
            try
            {
                // Get the maximum Product ID that matches the PRD pattern
                var existingIds = await _context.Products
                    .Where(p => p.ProductID != null && p.ProductID.StartsWith("PRD"))
                    .Select(p => p.ProductID)
                    .ToListAsync();

                int nextNumber = 1;

                if (existingIds.Any())
                {
                    // Extract numbers from existing IDs
                    var numbers = existingIds
                        .Select(id =>
                        {
                            if (id.Length > 3 && int.TryParse(id.Substring(3), out var num))
                                return num;
                            return 0;
                        })
                        .Where(num => num > 0)
                        .ToList();

                    if (numbers.Any())
                    {
                        nextNumber = numbers.Max() + 1;
                    }
                }

                return "PRD" + nextNumber.ToString("D7");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in manual ID generation");
                // Fallback: timestamp-based ID
                return "PRD" + DateTime.Now.ToString("yyyyMMddHHmmss");
            }
        }
    }
}