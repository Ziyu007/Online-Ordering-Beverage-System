using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Models;
using Mini_Project.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Mini_Project.Controllers
{
    public class InventoryManagementController : BaseAuthController
    {
        private readonly DB _context;
        private readonly ILogger<InventoryManagementController> _logger;

        public InventoryManagementController(DB context, ILogger<InventoryManagementController> logger = null)
        {
            _context = context;
            _logger = logger;

            // Set multiple allowed roles
            AllowedRoles = new List<string> { "Administrator", "Staff" };
        }

        // Helper method to get current admin object
        private async Task<UserBase> GetCurrentUserAsync()
        {
            try
            {
                // Get user ID from session
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId))
                {
                    _logger?.LogWarning("No user ID found in session");
                    return null;
                }

                // Get the user from the Users table (TPH inheritance)
                var user = await _context.Users
                    .FirstOrDefaultAsync(u => u.UserID == userId);

                if (user == null)
                {
                    _logger?.LogWarning($"No user found with ID: {userId}");
                    return null;
                }

                // Ensure Profile has a value
                if (string.IsNullOrEmpty(user.Profile))
                {
                    user.Profile = "/images/default-avatar.png";
                    await _context.SaveChangesAsync();
                }

                Console.WriteLine($"✅ User found: {user.Name} (ID: {user.UserID}, Role: {user.Role})");
                return user;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting current user");
                return null;
            }
        }

        // ============================================
        // INVENTORY TRANSACTIONS LISTING
        // ============================================

        public async Task<IActionResult> Inventory(TransactionListVM filter)
        {

            // ✅ Handle success and error messages
            if (TempData["SuccessMessage"] != null)
            {
                ViewData["SuccessMessage"] = TempData["SuccessMessage"].ToString();
                ViewBag.SuccessMessage = TempData["SuccessMessage"].ToString();
            }

            if (TempData["Error"] != null)
            {
                ViewData["ErrorMessage"] = TempData["Error"].ToString();
                ViewBag.ErrorMessage = TempData["Error"].ToString();
            }

            try
            {
                // Get admin using the helper method
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    TempData["Error"] = "Please log in as administrator.";
                    return RedirectToAction("Login", "Account");
                }

                Console.WriteLine($"Admin accessing inventory: {admin.Name} ({admin.UserID})");

                const int defaultPageSize = 30;
                if (filter.Page <= 0) filter.Page = 1;
                if (filter.PageSize <= 0) filter.PageSize = defaultPageSize;

                // Validate dates - cannot be in the future
                var today = DateTime.Today;
                if (filter.DateFrom.HasValue && filter.DateFrom.Value.Date > today)
                {
                    ModelState.AddModelError("DateFrom", "Date cannot be in the future");
                    filter.DateFrom = null;
                }

                if (filter.DateTo.HasValue && filter.DateTo.Value.Date > today)
                {
                    ModelState.AddModelError("DateTo", "Date cannot be in the future");
                    filter.DateTo = null;
                }

                var query = _context.InventoryTransactions
                    .Include(it => it.Product)
                    .Include(it => it.Administrator)
                    .AsQueryable();

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var term = filter.SearchTerm.Trim();
                    query = query.Where(it =>
                        it.Product.ProductName.Contains(term) ||
                        it.ProductID.Contains(term) ||
                        it.Name.Contains(term) ||
                        it.TransactionID.Contains(term));
                }

                if (filter.TypeFilter.HasValue)
                {
                    query = query.Where(it => it.Type == filter.TypeFilter.Value);
                }

                if (filter.DateFrom.HasValue)
                {
                    query = query.Where(it => it.TransactionDate >= filter.DateFrom.Value);
                }

                if (filter.DateTo.HasValue)
                {
                    query = query.Where(it => it.TransactionDate <= filter.DateTo.Value);
                }

                filter.TotalCount = await query.CountAsync();
                var skip = (filter.Page - 1) * filter.PageSize;

                // Use TransactionListVM
                filter.Items = await query
                    .OrderByDescending(it => it.TransactionDate)
                    .ThenByDescending(it => it.TransactionTime)
                    .Skip(skip)
                    .Take(filter.PageSize)
                    .Select(it => new TransactionListVM
                    {
                        TransactionID = it.TransactionID,
                        ProductID = it.ProductID,
                        ProductName = it.Product.ProductName,
                        AdminName = it.Administrator != null ? it.Administrator.Name : "System",
                        TransactionDate = it.TransactionDate,
                        TransactionTime = it.TransactionTime,
                        Type = it.Type,
                        Quantity = it.Quantity,
                        TransactionName = it.Name,
                        Description = it.Description
                    })
                    .ToListAsync();

                // ========== ADD: Calculate Statistics for Initial Load ==========
                // Create stats query with same filters
                var statsQuery = _context.InventoryTransactions
                    .Include(it => it.Product)
                    .AsQueryable();

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var term = filter.SearchTerm.Trim();
                    statsQuery = statsQuery.Where(it =>
                        it.Product.ProductName.Contains(term) ||
                        it.ProductID.Contains(term) ||
                        it.Name.Contains(term) ||
                        it.TransactionID.Contains(term));
                }

                if (filter.TypeFilter.HasValue)
                {
                    statsQuery = statsQuery.Where(it => it.Type == filter.TypeFilter.Value);
                }

                if (filter.DateFrom.HasValue)
                {
                    statsQuery = statsQuery.Where(it => it.TransactionDate >= filter.DateFrom.Value);
                }

                if (filter.DateTo.HasValue)
                {
                    statsQuery = statsQuery.Where(it => it.TransactionDate <= filter.DateTo.Value);
                }

                // Calculate statistics
                var inventoryStats = new InventoryStatsVM
                {
                    TotalAdjustments = await statsQuery.CountAsync(),
                    IncomingCount = await statsQuery.CountAsync(it => it.Type == TransactionType.Incoming),
                    OutgoingCount = await statsQuery.CountAsync(it => it.Type == TransactionType.Outgoing),
                    TodayCount = await statsQuery.CountAsync(it => it.TransactionDate.Date == DateTime.Today)
                };

                // Pass statistics to ViewData
                ViewData["InventoryStats"] = inventoryStats;
                // ========== END ADD ==========

                // Store filter values in ViewBag for the view
                ViewBag.SearchTerm = filter.SearchTerm;
                ViewBag.TypeFilter = filter.TypeFilter;
                ViewBag.DateFrom = filter.DateFrom?.ToString("yyyy-MM-dd");
                ViewBag.DateTo = filter.DateTo?.ToString("yyyy-MM-dd");
                ViewBag.PageSize = filter.PageSize;
                ViewBag.Page = filter.Page;

                return View("~/Views/InventoryManagement/Inventory.cshtml", filter);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading inventory page");

                // ✅ Preserve success message even on error
                if (TempData["SuccessMessage"] != null)
                {
                    ViewData["SuccessMessage"] = TempData["SuccessMessage"].ToString();
                    ViewBag.SuccessMessage = TempData["SuccessMessage"].ToString();
                }

                TempData["Error"] = "Error loading inventory data. Please try again.";
                ViewData["ErrorMessage"] = "Error loading inventory data. Please try again.";

                // Return empty stats on error
                ViewData["InventoryStats"] = new InventoryStatsVM();
                return View("~/Views/InventoryManagement/Inventory.cshtml", new TransactionListVM());
            }
        }

        // ============================================
        // AJAX PARTIAL VIEWS FOR INVENTORY
        // ============================================

        [HttpGet]
        public async Task<IActionResult> InventoryTablePartial(
            string searchTerm = null,
            string typeFilter = null,
            DateTime? dateFrom = null,
            DateTime? dateTo = null,
            int page = 1,
            int pageSize = 30)
        {
            try
            {
                // Verify admin is authenticated
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    // Return empty table with pagination info
                    var emptyFilter = new TransactionListVM
                    {
                        Items = new List<TransactionListVM>(),
                        Page = page,
                        PageSize = pageSize,
                        TotalCount = 0
                    };

                    ViewBag.TotalPages = 1;
                    ViewBag.CurrentPage = 1;
                    ViewBag.HasActiveFilters = false;

                    return PartialView("~/Views/InventoryManagement/_InventoryTablePartial.cshtml", emptyFilter);
                }

                var filter = new TransactionListVM
                {
                    SearchTerm = searchTerm,
                    Page = page,
                    PageSize = pageSize,
                    DateFrom = dateFrom,
                    DateTo = dateTo
                };

                // Parse the TypeFilter from string to enum
                if (!string.IsNullOrWhiteSpace(typeFilter))
                {
                    if (Enum.TryParse<TransactionType>(typeFilter, out var parsedType))
                    {
                        filter.TypeFilter = parsedType;
                    }
                    else
                    {
                        filter.TypeFilter = null;
                    }
                }

                if (filter.Page <= 0) filter.Page = 1;
                if (filter.PageSize <= 0) filter.PageSize = 30;

                // Validate dates - cannot be in the future
                var today = DateTime.Today;
                if (filter.DateFrom.HasValue && filter.DateFrom.Value.Date > today)
                {
                    filter.DateFrom = null;
                }

                if (filter.DateTo.HasValue && filter.DateTo.Value.Date > today)
                {
                    filter.DateTo = null;
                }

                var query = _context.InventoryTransactions
                    .Include(it => it.Product)
                    .Include(it => it.Administrator)
                    .AsQueryable();

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var term = filter.SearchTerm.Trim();
                    query = query.Where(it =>
                        it.Product.ProductName.Contains(term) ||
                        it.ProductID.Contains(term) ||
                        it.Name.Contains(term) ||
                        it.TransactionID.Contains(term));
                }

                if (filter.TypeFilter.HasValue)
                {
                    query = query.Where(it => it.Type == filter.TypeFilter.Value);
                }

                if (filter.DateFrom.HasValue)
                {
                    query = query.Where(it => it.TransactionDate >= filter.DateFrom.Value);
                }

                if (filter.DateTo.HasValue)
                {
                    query = query.Where(it => it.TransactionDate <= filter.DateTo.Value);
                }

                filter.TotalCount = await query.CountAsync();
                var skip = (filter.Page - 1) * filter.PageSize;

                // Use TransactionListVM
                filter.Items = await query
                    .OrderByDescending(it => it.TransactionDate)
                    .ThenByDescending(it => it.TransactionTime)
                    .Skip(skip)
                    .Take(filter.PageSize)
                    .Select(it => new TransactionListVM
                    {
                        TransactionID = it.TransactionID,
                        ProductID = it.ProductID,
                        ProductName = it.Product.ProductName,
                        AdminName = it.Administrator != null ? it.Administrator.Name : "System",
                        TransactionDate = it.TransactionDate,
                        TransactionTime = it.TransactionTime,
                        Type = it.Type,
                        Quantity = it.Quantity,
                        TransactionName = it.Name,
                        Description = it.Description
                    })
                    .ToListAsync();

                // Calculate pagination info for AJAX updates
                var totalPages = (int)Math.Ceiling(filter.TotalCount / (double)filter.PageSize);
                if (totalPages == 0) totalPages = 1;

                ViewBag.TotalPages = totalPages;
                ViewBag.CurrentPage = filter.Page;
                ViewBag.HasActiveFilters = !string.IsNullOrWhiteSpace(filter.SearchTerm) ||
                                          filter.TypeFilter != null ||
                                          filter.DateFrom != null ||
                                          filter.DateTo != null;

                // Return the correct partial view
                return PartialView("~/Views/InventoryManagement/_InventoryTablePartial.cshtml", filter);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading inventory table partial");
                var filter = new TransactionListVM
                {
                    Items = new List<TransactionListVM>(),
                    TotalCount = 0,
                    Page = page,
                    PageSize = pageSize
                };
                ViewBag.TotalPages = 1;
                ViewBag.CurrentPage = 1;
                ViewBag.HasActiveFilters = false;
                return PartialView("~/Views/InventoryManagement/_InventoryTablePartial.cshtml", filter);
            }
        }

        [HttpGet]
        public async Task<IActionResult> InventoryStatsPartial(
            string searchTerm = null,
            string typeFilter = null,
            DateTime? dateFrom = null,
            DateTime? dateTo = null)
        {
            try
            {
                // Verify admin is authenticated
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    var inventoryStats = new InventoryStatsVM
                    {
                        TotalAdjustments = 0,
                        IncomingCount = 0,
                        OutgoingCount = 0,
                        TodayCount = 0
                    };
                    return PartialView("~/Views/InventoryManagement/_InventoryStatsPartial.cshtml", inventoryStats);
                }

                var query = _context.InventoryTransactions
                    .Include(it => it.Product)
                    .AsQueryable();

                // Validate dates - cannot be in the future
                var today = DateTime.Today;
                if (dateFrom.HasValue && dateFrom.Value.Date > today)
                {
                    dateFrom = null;
                }

                if (dateTo.HasValue && dateTo.Value.Date > today)
                {
                    dateTo = null;
                }

                if (!string.IsNullOrWhiteSpace(searchTerm))
                {
                    var term = searchTerm.Trim();
                    query = query.Where(t =>
                        t.Product.ProductName.Contains(term) ||
                        t.ProductID.Contains(term) ||
                        t.TransactionID.Contains(term) ||
                        t.Name.Contains(term));
                }

                // Parse the TypeFilter from string to enum
                if (!string.IsNullOrWhiteSpace(typeFilter))
                {
                    if (Enum.TryParse<TransactionType>(typeFilter, out var parsedType))
                    {
                        query = query.Where(t => t.Type == parsedType);
                    }
                }

                if (dateFrom.HasValue)
                {
                    query = query.Where(t => t.TransactionDate >= dateFrom.Value);
                }

                if (dateTo.HasValue)
                {
                    query = query.Where(t => t.TransactionDate <= dateTo.Value);
                }

                var totalAdjustments = await query.CountAsync();
                var incomingCount = await query.CountAsync(t => t.Type == TransactionType.Incoming);
                var outgoingCount = await query.CountAsync(t => t.Type == TransactionType.Outgoing);
                var todayCount = await query.CountAsync(t => t.TransactionDate.Date == DateTime.Today);

                var stats = new InventoryStatsVM
                {
                    TotalAdjustments = totalAdjustments,
                    IncomingCount = incomingCount,
                    OutgoingCount = outgoingCount,
                    TodayCount = todayCount
                };

                return PartialView("~/Views/InventoryManagement/_InventoryStatsPartial.cshtml", stats);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error loading inventory stats");
                var stats = new InventoryStatsVM
                {
                    TotalAdjustments = 0,
                    IncomingCount = 0,
                    OutgoingCount = 0,
                    TodayCount = 0
                };
                return PartialView("~/Views/InventoryManagement/_InventoryStatsPartial.cshtml", stats);
            }
        }

        // ============================================
        // STOCK ADJUSTMENT METHODS
        // ============================================

        [HttpGet]
        public async Task<IActionResult> StockAdjustment()
        {
            // Verify admin first
            var admin = await GetCurrentUserAsync();
            if (admin == null)
            {
                TempData["Error"] = "Please log in as administrator.";
                return RedirectToAction("Login", "Account");
            }

            Console.WriteLine($"StockAdjustment GET called by admin: {admin.Name} ({admin.UserID})");

            // Initialize with empty items
            var model = new CreateStockAdjustmentVM
            {
                Items = new List<TransactionItemVM>()
            };

            // Add one empty item to start with
            model.Items.Add(new TransactionItemVM());

            return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateStockAdjustment(CreateStockAdjustmentVM model)
        {
            try
            {
                // Get admin object
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    TempData["Error"] = "❌ Administrator authentication required. Please log in.";
                    return RedirectToAction("Login", "Account");
                }

                Console.WriteLine($"=== CREATE STOCK ADJUSTMENT STARTED ===");
                Console.WriteLine($"Admin: {admin.Name} (ID: {admin.UserID})");

                // ========== FIX 1: VALIDATE QUANTITY = 0 ==========
                // Add validation for quantity before checking ModelState
                if (model.Items != null && model.Items.Any())
                {
                    foreach (var item in model.Items)
                    {
                        // Validate quantity is greater than 0
                        if (item.QuantityChange <= 0)
                        {
                            ModelState.AddModelError($"Items[{model.Items.IndexOf(item)}].QuantityChange",
                                "Quantity must be greater than 0");
                        }

                        // Validate outgoing stock doesn't exceed current stock
                        if (item.Type == TransactionType.Outgoing && !string.IsNullOrEmpty(item.ProductID))
                        {
                            var product = await _context.Products
                                .FirstOrDefaultAsync(p => p.ProductID == item.ProductID);

                            if (product != null && item.QuantityChange > product.StockQuantity)
                            {
                                ModelState.AddModelError($"Items[{model.Items.IndexOf(item)}].QuantityChange",
                                    $"❌ Cannot deduct {item.QuantityChange} from {product.ProductName}. Only {product.StockQuantity} available.");
                            }
                        }
                    }
                }

                // FIX: Safer way to remove validation for JavaScript-populated fields
                var keysToRemove = new List<string>();
                foreach (var key in ModelState.Keys)
                {
                    if (key != null && (key.Contains("ProductName") || key.Contains("CurrentStock")))
                    {
                        keysToRemove.Add(key);
                    }
                }

                // Remove the keys
                foreach (var key in keysToRemove)
                {
                    ModelState.Remove(key);
                }

                // Check ModelState for remaining errors
                if (!ModelState.IsValid)
                {
                    Console.WriteLine("ModelState is NOT valid:");
                    foreach (var key in ModelState.Keys)
                    {
                        var errors = ModelState[key].Errors;
                        if (errors.Count > 0)
                        {
                            Console.WriteLine($"  {key}: {string.Join(", ", errors.Select(e => e.ErrorMessage))}");
                        }
                    }

                    // Create error message from validation errors
                    var errorMessages = ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage)
                        .Where(m => !string.IsNullOrEmpty(m))
                        .ToList();

                    if (errorMessages.Any())
                    {
                        TempData["Error"] = string.Join("<br>", errorMessages);
                    }
                    else
                    {
                        TempData["Error"] = "❌ Please correct the form errors.";
                    }

                    // Ensure items list exists for returning to view
                    if (model.Items == null || !model.Items.Any())
                    {
                        model.Items = new List<TransactionItemVM>();
                        model.Items.Add(new TransactionItemVM());
                    }

                    return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                }

                // Filter out items without product selected AND items with quantity <= 0
                var validItems = model.Items
                    .Where(item => !string.IsNullOrEmpty(item.ProductID) && item.QuantityChange > 0)
                    .ToList();

                if (!validItems.Any())
                {
                    Console.WriteLine("ERROR: No valid items after filtering!");
                    TempData["Error"] = "❌ Please add at least one valid item with product and positive quantity (> 0).";

                    // Keep existing items for display
                    if (model.Items == null || !model.Items.Any())
                    {
                        model.Items = new List<TransactionItemVM>();
                        model.Items.Add(new TransactionItemVM());
                    }

                    return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                }

                Console.WriteLine($"Processing {validItems.Count} valid items...");

                var today = DateTime.Now.Date;
                var nowTime = DateTime.Now.TimeOfDay;
                var transactionList = new List<InventoryTransaction>();

                using (var transaction = await _context.Database.BeginTransactionAsync())
                {
                    try
                    {
                        // Start with the next transaction ID
                        var lastTransaction = await _context.InventoryTransactions
                            .Where(t => t.TransactionID != null && t.TransactionID.StartsWith("TST"))
                            .OrderByDescending(t => t.TransactionID)
                            .FirstOrDefaultAsync();

                        int nextNumber = 1;
                        if (lastTransaction != null && !string.IsNullOrEmpty(lastTransaction.TransactionID))
                        {
                            var idString = lastTransaction.TransactionID;
                            if (idString.Length > 3)
                            {
                                var numericPart = idString.Substring(3);
                                if (int.TryParse(numericPart, out int lastNumber))
                                {
                                    nextNumber = lastNumber + 1;
                                }
                            }
                        }

                        // Generate IDs sequentially
                        var transactionIds = new List<string>();
                        for (int i = 0; i < validItems.Count; i++)
                        {
                            transactionIds.Add($"TST{nextNumber.ToString().PadLeft(7, '0')}");
                            nextNumber++;
                        }

                        for (int i = 0; i < validItems.Count; i++)
                        {
                            var item = validItems[i];
                            var transactionId = transactionIds[i];

                            Console.WriteLine($"Processing item {i + 1}: ProductID={item.ProductID}, Type={item.Type}, Qty={item.QuantityChange}, TransactionID={transactionId}");

                            var product = await _context.Products
                                .FirstOrDefaultAsync(p => p.ProductID == item.ProductID);

                            if (product == null)
                            {
                                Console.WriteLine($"ERROR: Product {item.ProductID} not found!");
                                TempData["Error"] = $"❌ Product with ID {item.ProductID} not found.";
                                await transaction.RollbackAsync();

                                // Return with existing data
                                return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                            }

                            Console.WriteLine($"Product found: {product.ProductName}, Current stock: {product.StockQuantity}");

                            // Calculate new stock
                            int newStock;
                            if (item.Type == TransactionType.Incoming)
                            {
                                newStock = product.StockQuantity + item.QuantityChange;
                                Console.WriteLine($"  Adding {item.QuantityChange}. New stock: {newStock}");
                            }
                            else // Outgoing
                            {
                                // Double-check quantity (should already be validated above)
                                if (item.QuantityChange > product.StockQuantity)
                                {
                                    Console.WriteLine($"ERROR: Cannot deduct {item.QuantityChange} from {product.ProductName}. Only {product.StockQuantity} available!");
                                    TempData["Error"] = $"❌ Cannot deduct {item.QuantityChange} from '{product.ProductName}'. Only {product.StockQuantity} available.";
                                    await transaction.RollbackAsync();
                                    return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                                }
                                newStock = product.StockQuantity - item.QuantityChange;
                                Console.WriteLine($"  Deducting {item.QuantityChange}. New stock: {newStock}");
                            }

                            // Ensure stock doesn't go negative (extra safety check)
                            if (newStock < 0)
                            {
                                Console.WriteLine($"ERROR: Stock would go negative! Current: {product.StockQuantity}, Change: {item.QuantityChange}");
                                TempData["Error"] = $"❌ Stock cannot be negative for '{product.ProductName}'.";
                                await transaction.RollbackAsync();
                                return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                            }

                            // Update product stock
                            product.StockQuantity = newStock;
                            product.ProductStatus = newStock > 0 ? ProductStatus.Available : ProductStatus.OutOfStock;

                            Console.WriteLine($"  Updated product: Stock={product.StockQuantity}, Status={product.ProductStatus}");

                            // Create inventory transaction with unique ID
                            var tx = new InventoryTransaction
                            {
                                TransactionID = transactionId,
                                ProductID = product.ProductID,
                                AdminID = admin.UserID,
                                TransactionDate = today,
                                TransactionTime = nowTime,
                                Type = item.Type,
                                Quantity = item.QuantityChange,
                                Name = !string.IsNullOrEmpty(item.TransactionName) ? item.TransactionName :
                                      (item.Type == TransactionType.Incoming ? "Stock Refill" : "Stock Deduction"),
                                Description = item.Description
                            };

                            Console.WriteLine($"  Creating transaction: ID={tx.TransactionID}, Name='{tx.Name}'");

                            // Use AddAsync to add the transaction
                            await _context.InventoryTransactions.AddAsync(tx);
                            transactionList.Add(tx);

                            // Mark product as modified
                            _context.Entry(product).State = EntityState.Modified;
                        }

                        Console.WriteLine("Attempting to save to database...");
                        var saveResult = await _context.SaveChangesAsync();
                        Console.WriteLine($"Save result: {saveResult} rows affected");

                        if (saveResult > 0)
                        {
                            await transaction.CommitAsync();
                            Console.WriteLine($"Transaction committed! Created {transactionList.Count} transactions.");

                            // ✅ SUCCESS: Store success message in TempData and redirect
                            TempData["SuccessMessage"] = $"✅ Stock adjustment created successfully! {transactionList.Count} transaction(s) recorded.";
                            TempData.Remove("Error"); // Clear any existing error messages

                            Console.WriteLine($"Redirecting to Inventory page with success message: {TempData["SuccessMessage"]}");

                            return RedirectToAction("Inventory");
                        }
                        else
                        {
                            Console.WriteLine("WARNING: SaveChangesAsync returned 0 affected rows!");
                            await transaction.RollbackAsync();
                            TempData["Error"] = "❌ No changes were saved. Please try again.";
                            return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                        }
                    }
                    catch (DbUpdateException dbEx)
                    {
                        await transaction.RollbackAsync();
                        Console.WriteLine($"=== DB UPDATE EXCEPTION ===");
                        Console.WriteLine($"Message: {dbEx.Message}");
                        Console.WriteLine($"Inner: {dbEx.InnerException?.Message}");

                        var sqlException = dbEx.InnerException as Microsoft.Data.SqlClient.SqlException;
                        if (sqlException != null)
                        {
                            Console.WriteLine($"SQL Error Number: {sqlException.Number}");
                            Console.WriteLine($"SQL Error Message: {sqlException.Message}");
                        }

                        _logger?.LogError(dbEx, "Database error creating stock adjustment");
                        TempData["Error"] = $"❌ Database error: {dbEx.InnerException?.Message ?? dbEx.Message}";
                        return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync();
                        Console.WriteLine($"=== GENERAL EXCEPTION ===");
                        Console.WriteLine($"Message: {ex.Message}");
                        Console.WriteLine($"Stack: {ex.StackTrace}");

                        _logger?.LogError(ex, "Error creating stock adjustment");
                        TempData["Error"] = $"❌ Error creating stock adjustment: {ex.Message}";
                        return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"=== OUTER EXCEPTION ===");
                Console.WriteLine($"Message: {ex.Message}");
                Console.WriteLine($"Stack: {ex.StackTrace}");

                _logger?.LogError(ex, "Error in CreateStockAdjustment");
                TempData["Error"] = $"❌ Error: {ex.Message}";

                // Ensure items list exists for returning to view
                if (model.Items == null || !model.Items.Any())
                {
                    model.Items = new List<TransactionItemVM>();
                    model.Items.Add(new TransactionItemVM());
                }

                return View("~/Views/InventoryManagement/StockAdjustment.cshtml", model);
            }
        }

        // ============================================
        // AJAX METHODS FOR STOCK ADJUSTMENT
        // ============================================

        [HttpGet]
        public async Task<IActionResult> GetProductsForAdjustment()
        {
            try
            {
                // Verify admin is authenticated
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    return Json(new List<object>());
                }

                var products = await _context.Products
                    .Include(p => p.Category)
                    .OrderBy(p => p.ProductName)
                    .Select(p => new
                    {
                        productID = p.ProductID,
                        productName = p.ProductName,
                        categoryName = p.Category != null ? p.Category.CategoryName : "Uncategorized",
                        stockQuantity = p.StockQuantity
                    })
                    .ToListAsync();

                return Json(products);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting products for adjustment");
                return Json(new List<object>());
            }
        }

        // ============================================
        // VERIFY STOCK ADJUSTMENT
        // ============================================

        [HttpGet]
        public async Task<IActionResult> VerifyStockAdjustment(string productId, int quantity, string type)
        {
            try
            {
                // Verify admin is authenticated
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    return Json(new { success = false, message = "Authentication required" });
                }

                var product = await _context.Products.FindAsync(productId);
                if (product == null)
                {
                    return Json(new { success = false, message = "Product not found" });
                }

                if (Enum.TryParse<TransactionType>(type, out var transactionType))
                {
                    int newStock;
                    string message;

                    if (transactionType == TransactionType.Incoming)
                    {
                        newStock = product.StockQuantity + quantity;
                        message = $"Stock will increase from {product.StockQuantity} to {newStock}";
                    }
                    else
                    {
                        if (quantity > product.StockQuantity)
                        {
                            return Json(new
                            {
                                success = false,
                                message = $"Cannot deduct {quantity}. Only {product.StockQuantity} available."
                            });
                        }
                        newStock = product.StockQuantity - quantity;
                        message = $"Stock will decrease from {product.StockQuantity} to {newStock}";
                    }

                    return Json(new
                    {
                        success = true,
                        currentStock = product.StockQuantity,
                        newStock = newStock,
                        message = message,
                        willBeOutOfStock = newStock == 0
                    });
                }

                return Json(new { success = false, message = "Invalid transaction type" });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error verifying stock adjustment");
                return Json(new { success = false, message = "Error verifying stock adjustment" });
            }
        }

        // ============================================
        // GET PRODUCT TRANSACTION HISTORY
        // ============================================

        [HttpGet]
        public async Task<IActionResult> GetProductTransactionHistory(string productId)
        {
            try
            {
                // Verify admin is authenticated
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    return Json(new { success = false, message = "Authentication required" });
                }

                var transactions = await _context.InventoryTransactions
                    .Include(t => t.Administrator)
                    .Where(t => t.ProductID == productId)
                    .OrderByDescending(t => t.TransactionDate)
                    .ThenByDescending(t => t.TransactionTime)
                    .Select(t => new
                    {
                        t.TransactionID,
                        Date = t.TransactionDate.ToString("yyyy-MM-dd"),
                        Time = t.TransactionTime.ToString(@"hh\:mm"),
                        Type = t.Type.ToString(),
                        t.Quantity,
                        AdminName = t.Administrator != null ? t.Administrator.Name : "System",
                        TransactionName = t.Name,
                        t.Description
                    })
                    .ToListAsync();

                var product = await _context.Products
                    .Where(p => p.ProductID == productId)
                    .Select(p => new
                    {
                        p.ProductName,
                        p.StockQuantity,
                        p.ProductStatus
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
                _logger?.LogError(ex, "Error getting product transaction history");
                return Json(new { success = false, message = ex.Message });
            }
        }

        // ============================================
        // OTHER AJAX METHODS
        // ============================================

        [HttpGet]
        public async Task<IActionResult> GetTotalCount(
            string searchTerm = null,
            string typeFilter = null,
            DateTime? dateFrom = null,
            DateTime? dateTo = null)
        {
            try
            {
                // Verify admin is authenticated
                var admin = await GetCurrentUserAsync();
                if (admin == null)
                {
                    return Json(new
                    {
                        success = false,
                        message = "Authentication required",
                        totalCount = 0
                    });
                }

                var query = _context.InventoryTransactions
                    .Include(it => it.Product)
                    .AsQueryable();

                if (!string.IsNullOrWhiteSpace(searchTerm))
                {
                    var term = searchTerm.Trim();
                    query = query.Where(it =>
                        it.Product.ProductName.Contains(term) ||
                        it.ProductID.Contains(term) ||
                        it.Name.Contains(term) ||
                        it.TransactionID.Contains(term));
                }

                // Parse the TypeFilter from string to enum
                if (!string.IsNullOrWhiteSpace(typeFilter))
                {
                    if (Enum.TryParse<TransactionType>(typeFilter, out var parsedType))
                    {
                        query = query.Where(it => it.Type == parsedType);
                    }
                }

                if (dateFrom.HasValue)
                {
                    query = query.Where(it => it.TransactionDate >= dateFrom.Value);
                }

                if (dateTo.HasValue)
                {
                    query = query.Where(it => it.TransactionDate <= dateTo.Value);
                }

                var totalCount = await query.CountAsync();

                return Json(new
                {
                    success = true,
                    totalCount = totalCount
                });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting total count");
                return Json(new
                {
                    success = false,
                    message = "Error getting total count",
                    totalCount = 0
                });
            }
        }
    }
}