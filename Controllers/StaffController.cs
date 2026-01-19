using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Helpers;
using Mini_Project.Hubs;
using Mini_Project.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Mini_Project.Controllers
{
    public class StaffController : BaseAuthController
    {
        private readonly DB _context;
        private readonly IHubContext<OrderHub> _orderHub;

        public StaffController(DB context, IHubContext<OrderHub> orderHub)
        {
            _context = context;
            _orderHub = orderHub;
            RequiredRole = "Staff";
        }

        // ==========================================
        // DASHBOARD SECTION
        // ==========================================

        public async Task<IActionResult> Dashboard(string status = "all")
        {
            // Get current staff user from database to ensure we have latest profile
            var userEmail = HttpContext.Session.GetString("UserEmail");
            if (!string.IsNullOrEmpty(userEmail))
            {
                var staff = await _context.Staffs
                    .FirstOrDefaultAsync(s => s.Email == userEmail);

                if (staff != null)
                {
                    // Update session with latest staff data
                    HttpContext.Session.SetString("UserName", staff.Name);
                    HttpContext.Session.SetString("UserEmail", staff.Email);
                    HttpContext.Session.SetString("UserAvatar", staff.Profile ?? "");

                    // Also set ViewData for immediate use
                    ViewData["UserAvatar"] = staff.Profile ?? "";
                    ViewData["UserName"] = staff.Name;
                }
            }

            await LoadDashboardData(status);
            var orders = await GetFilteredOrders(status, 5);
            // Get dashboard stats
            var pendingOrders = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Pending).CountAsync();
            var preparingOrders = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Preparing).CountAsync();
            var completedToday = await _context.Order
                .Where(o => o.OrderStatus == OrderStatus.Completed && o.OrderDate.Date == DateTime.UtcNow.Date)
                .CountAsync();

            // Pass stats to ViewBag and ViewData
            ViewBag.PendingOrders = pendingOrders;
            ViewBag.PreparingOrders = preparingOrders;
            ViewBag.CompletedToday = completedToday;
            ViewBag.CurrentFilter = status;

            // Also set in ViewData for layout
            ViewData["PendingOrders"] = pendingOrders;
            ViewData["TodayOrders"] = pendingOrders + preparingOrders; // Or whatever makes sense for "today"

            return View(orders);
        }

        public async Task<IActionResult> GetOrdersAndStats(string status = "all")
        {
            await LoadDashboardData(status);
            var orders = await GetFilteredOrders(status, 5);
            return PartialView("_OrdersAndStatsPartial", orders);
        }

        private async Task LoadDashboardData(string status)
        {
            var pendingCount = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Pending).CountAsync();
            var preparingCount = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Preparing).CountAsync();
            var completedTodayCount = await _context.Order
                .Where(o => o.OrderStatus == OrderStatus.Completed && o.OrderDate == DateTime.UtcNow.Date)
                .CountAsync();

            ViewBag.PendingOrders = pendingCount;
            ViewBag.PreparingOrders = preparingCount;
            ViewBag.CompletedToday = completedTodayCount;
            ViewBag.CurrentFilter = status;
        }

        // ==========================================
        // ORDER MANAGEMENT SECTION
        // ==========================================

        public async Task<IActionResult> OrderManagement(string status = "all")
        {
            var orders = await GetFilteredOrders(status);

            // 创建 OrderStatistics 对象
            var statistics = new OrderStatistics
            {
                TotalOrders = await _context.Order.CountAsync(),
                PendingOrders = await _context.Order.CountAsync(o => o.OrderStatus == OrderStatus.Pending),
                PreparingOrders = await _context.Order.CountAsync(o => o.OrderStatus == OrderStatus.Preparing),
                ReadyOrders = await _context.Order.CountAsync(o => o.OrderStatus == OrderStatus.ReadyForPickup),
                CompletedToday = await _context.Order.CountAsync(o =>
                    o.OrderStatus == OrderStatus.Completed && o.OrderDate == DateTime.UtcNow.Date),
                CompletedOrders = await _context.Order.CountAsync(o => o.OrderStatus == OrderStatus.Completed),
                CancelledOrders = await _context.Order.CountAsync(o => o.OrderStatus == OrderStatus.Cancelled),
                TotalRevenueToday = await _context.Payment
                    .Where(p => p.PaymentDate == DateTime.UtcNow.Date && p.PaymentStatus == PaymentStatus.Completed)
                    .SumAsync(p => (decimal?)p.AmountPaid) ?? 0
            };
            var pendingOrders = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Pending).CountAsync();
            var preparingOrders = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Preparing).CountAsync();
            var completedToday = await _context.Order
                .Where(o => o.OrderStatus == OrderStatus.Completed && o.OrderDate.Date == DateTime.UtcNow.Date)
                .CountAsync();

            // Pass stats to ViewBag and ViewData
            ViewBag.PendingOrders = pendingOrders;
            ViewBag.PreparingOrders = preparingOrders;
            ViewBag.CompletedToday = completedToday;
            ViewBag.CurrentFilter = status;

            // Also set in ViewData for layout
            ViewData["PendingOrders"] = pendingOrders;
            ViewData["TodayOrders"] = pendingOrders + preparingOrders;
            var viewModel = new OrderManagementViewModel
            {
                Orders = orders,
                Statistics = statistics  // 正确的类型
            };

            // 存储统计数据
            ViewData["PendingOrders"] = statistics.PendingOrders;
            ViewData["TodayOrders"] = await _context.Order
                .CountAsync(o => o.OrderDate == DateTime.UtcNow.Date);

            return View(viewModel);
        }

        // GET: Search Orders with sorting and real-time filtering
        // GET: Search Orders with sorting and real-time filtering
        public async Task<IActionResult> SearchOrders(
            string searchTerm,
            string status,
            string sortColumn = "orderDate",
            string sortDirection = "desc",
            string startDate = "",
            string endDate = "")
        {
            try
            {
                IQueryable<Order> query = _context.Order
                    .Include(o => o.Customer)
                    .Include(o => o.OrderedItems)
                        .ThenInclude(oi => oi.Product);

                // Apply date filters if provided - FIXED VERSION
                // Replace the startDate / endDate handling inside SearchOrders with this block
                if (!string.IsNullOrEmpty(startDate))
                {
                    DateTime parsedStartDate;
                    var formats = new[] { "yyyy-MM-dd", "MM/dd/yyyy", "dd/MM/yyyy" };
                    if (DateTime.TryParseExact(startDate, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsedStartDate)
                        || DateTime.TryParse(startDate, out parsedStartDate))
                    {
                        var startDateOnly = parsedStartDate.Date;
                        query = query.Where(o => o.OrderDate >= startDateOnly);
                        Console.WriteLine($"SearchOrders - parsedStartDate: {startDateOnly:yyyy-MM-dd}");
                    }
                    else
                    {
                        Console.WriteLine($"SearchOrders - failed to parse startDate '{startDate}'");
                    }
                }

                if (!string.IsNullOrEmpty(endDate))
                {
                    DateTime parsedEndDate;
                    var formats = new[] { "yyyy-MM-dd", "MM/dd/yyyy", "dd/MM/yyyy" };
                    if (DateTime.TryParseExact(endDate, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsedEndDate)
                        || DateTime.TryParse(endDate, out parsedEndDate))
                    {
                        // include the entire end day by using < next day
                        var nextDay = parsedEndDate.Date.AddDays(1);
                        query = query.Where(o => o.OrderDate < nextDay);
                        Console.WriteLine($"SearchOrders - parsedEndDate: {parsedEndDate:yyyy-MM-dd} (using < {nextDay:yyyy-MM-dd})");
                    }
                    else
                    {
                        Console.WriteLine($"SearchOrders - failed to parse endDate '{endDate}'");
                    }
                }

                // Apply status filter if provided
                if (!string.IsNullOrEmpty(status) && status != "all")
                {
                    OrderStatus? orderStatus = status.ToLower() switch
                    {
                        "pending" => OrderStatus.Pending,
                        "preparing" => OrderStatus.Preparing,
                        "ready" => OrderStatus.ReadyForPickup,
                        "completed" => OrderStatus.Completed,
                        "cancelled" => OrderStatus.Cancelled,
                        _ => null
                    };

                    if (orderStatus.HasValue)
                    {
                        query = query.Where(o => o.OrderStatus == orderStatus.Value);
                    }
                }

                // Apply search filter if provided
                if (!string.IsNullOrEmpty(searchTerm))
                {
                    searchTerm = searchTerm.ToLower();
                    query = query.Where(o =>
                        o.OrderID.ToLower().Contains(searchTerm) ||
                        (o.Customer != null && o.Customer.Name.ToLower().Contains(searchTerm)) ||
                        (o.Customer != null && o.Customer.Phone.Contains(searchTerm)) ||
                        o.OrderedItems.Any(oi => oi.Product != null && oi.Product.ProductName.ToLower().Contains(searchTerm))
                    );
                }

                // Apply sorting
                query = sortColumn?.ToLower() switch
                {
                    "orderid" => sortDirection == "asc" ? query.OrderBy(o => o.OrderID) : query.OrderByDescending(o => o.OrderID),
                    "customername" => sortDirection == "asc" ? query.OrderBy(o => o.Customer != null ? o.Customer.Name : "")
                                                             : query.OrderByDescending(o => o.Customer != null ? o.Customer.Name : ""),
                    "totalamount" => sortDirection == "asc" ? query.OrderBy(o => o.TotalAmount) : query.OrderByDescending(o => o.TotalAmount),
                    "orderstatus" => sortDirection == "asc" ? query.OrderBy(o => o.OrderStatus) : query.OrderByDescending(o => o.OrderStatus),
                    "orderdate" => sortDirection == "asc" ? query.OrderBy(o => o.OrderDate).ThenBy(o => o.OrderTime)
                                                          : query.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.OrderTime),
                    "pickuptime" => sortDirection == "asc" ? query.OrderBy(o => o.PickUpTime) : query.OrderByDescending(o => o.PickUpTime),
                    _ => query.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.OrderTime)
                };

                var orders = await query.ToListAsync();
                return PartialView("_OrderManagementTablePartial", orders);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in SearchOrders: {ex.Message}");
                return PartialView("_OrderManagementTablePartial", new List<Order>());
            }
        }

        // NEW METHOD: Get Filtered Counts for Badges
        // ============================================================================
        // COPY AND REPLACE YOUR GetFilteredCounts METHOD (Around Line 256-309)
        // ============================================================================
        [HttpGet]
        public async Task<IActionResult> GetFilteredCounts(
            string searchTerm = "",
            string startDate = "",
            string endDate = "")
        {
            try
            {
                IQueryable<Order> query = _context.Order
                    .Include(o => o.Customer)
                    .Include(o => o.OrderedItems)
                        .ThenInclude(oi => oi.Product);

                // Apply date filters - FIXED VERSION
                // Replace the startDate / endDate handling inside GetFilteredCounts with this block
                if (!string.IsNullOrEmpty(startDate))
                {
                    DateTime parsedStartDate;
                    var formats = new[] { "yyyy-MM-dd", "MM/dd/yyyy", "dd/MM/yyyy" };
                    if (DateTime.TryParseExact(startDate, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsedStartDate)
                        || DateTime.TryParse(startDate, out parsedStartDate))
                    {
                        query = query.Where(o => o.OrderDate >= parsedStartDate.Date);
                        Console.WriteLine($"GetFilteredCounts - parsedStartDate: {parsedStartDate:yyyy-MM-dd}");
                    }
                    else
                    {
                        Console.WriteLine($"GetFilteredCounts - failed to parse startDate '{startDate}'");
                    }
                }

                if (!string.IsNullOrEmpty(endDate))
                {
                    DateTime parsedEndDate;
                    var formats = new[] { "yyyy-MM-dd", "MM/dd/yyyy", "dd/MM/yyyy" };
                    if (DateTime.TryParseExact(endDate, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsedEndDate)
                        || DateTime.TryParse(endDate, out parsedEndDate))
                    {
                        var nextDay = parsedEndDate.Date.AddDays(1);
                        query = query.Where(o => o.OrderDate < nextDay);
                        Console.WriteLine($"GetFilteredCounts - parsedEndDate: {parsedEndDate:yyyy-MM-dd} (using < {nextDay:yyyy-MM-dd})");
                    }
                    else
                    {
                        Console.WriteLine($"GetFilteredCounts - failed to parse endDate '{endDate}'");
                    }
                }

                // Get counts for each status
                var totalOrders = await query.CountAsync();
                var pendingOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Pending);
                var preparingOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Preparing);
                var readyOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.ReadyForPickup);
                var completedOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Completed);
                var cancelledOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Cancelled);

                return Json(new
                {
                    success = true,
                    totalOrders = totalOrders,
                    pendingOrders = pendingOrders,
                    preparingOrders = preparingOrders,
                    readyOrders = readyOrders,
                    completedOrders = completedOrders,
                    cancelledOrders = cancelledOrders
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetFilteredCounts: {ex.Message}");
                return Json(new
                {
                    success = false,
                    message = "Error loading filtered counts"
                });
            }
        }
        // GET: Order Details Page
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                TempData["ErrorMessage"] = "Order ID is required!";
                return RedirectToAction("Staff");
            }

            var order = await _context.Order
                .Include(o => o.Customer)
                .Include(o => o.Staff)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                .Include(o => o.Payments)
                .FirstOrDefaultAsync(o => o.OrderID == id);

            if (order == null)
            {
                TempData["ErrorMessage"] = "Order not found!";
                return RedirectToAction("Staff");
            }

            return View(order);
        }

        // GET: Invoice Page 
        public async Task<IActionResult> Invoice(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                TempData["ErrorMessage"] = "Order ID is required!";
                return RedirectToAction("OrderManagement");
            }

            var order = await _context.Order
                .Include(o => o.Customer)
                .Include(o => o.Staff)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                .Include(o => o.Payments)
                .FirstOrDefaultAsync(o => o.OrderID == id);

            if (order == null)
            {
                TempData["ErrorMessage"] = "Order not found!";
                return RedirectToAction("OrderManagement");
            }

            return View(order);
        }

        // POST: Update Order Status - STRING BASED VERSION 
        [HttpPost]
        public async Task<IActionResult> UpdateStatus([FromBody] UpdateStatusRequest request)
        {
            try
            {
                Console.WriteLine($"=== UpdateStatus Called ===");
                Console.WriteLine($"OrderId: {request?.OrderId}");
                Console.WriteLine($"NewStatus: {request?.NewStatus}");

                if (request == null || string.IsNullOrEmpty(request.OrderId))
                {
                    Console.WriteLine("ERROR: Order ID is null or empty");
                    return Json(new { success = false, message = "Order ID is required" });
                }

                var order = await _context.Order
                    .FirstOrDefaultAsync(o => o.OrderID == request.OrderId);

                if (order == null)
                {
                    Console.WriteLine($"ERROR: Order {request.OrderId} not found in database");
                    return Json(new { success = false, message = "Order not found" });
                }

                Console.WriteLine($"Current Status: {order.OrderStatus}");

                // CRITICAL FIX: Handle both "ready" and "readyforpickup"
                OrderStatus newStatus;
                switch (request.NewStatus?.ToLower())
                {
                    case "preparing":
                        newStatus = OrderStatus.Preparing;
                        break;
                    case "ready":                    // YOUR DROPDOWN SENDS "ready"
                    case "readyforpickup":           // But you were only checking this
                        newStatus = OrderStatus.ReadyForPickup;
                        break;
                    case "completed":
                        newStatus = OrderStatus.Completed;
                        break;
                    case "cancelled":
                        newStatus = OrderStatus.Cancelled;
                        break;
                    default:
                        Console.WriteLine($"ERROR: Invalid status '{request.NewStatus}'");
                        return Json(new { success = false, message = $"Invalid status: {request.NewStatus}" });
                }

                // Validate status transition
                if (!IsValidStatusTransition(order.OrderStatus, request.NewStatus))
                {
                    Console.WriteLine($"ERROR: Invalid transition from {order.OrderStatus} to {newStatus}");
                    return Json(new
                    {
                        success = false,
                        message = $"Cannot change from {order.OrderStatus} to {newStatus}"
                    });
                }

                // Update order status
                var oldStatus = order.OrderStatus;
                order.OrderStatus = newStatus;

                // If order is completed, ensure payment is also completed
                if (newStatus == OrderStatus.Completed)
                {
                    var payment = await _context.Payment
                        .FirstOrDefaultAsync(p => p.OrderID == request.OrderId);

                    if (payment != null)
                    {
                        payment.PaymentStatus = PaymentStatus.Completed;
                        Console.WriteLine($"Payment marked as completed for order {request.OrderId}");
                    }
                }

                await _context.SaveChangesAsync();
                Console.WriteLine($"SUCCESS: Order {request.OrderId} updated from {oldStatus} to {newStatus}");
                try
                {
                    await _orderHub.Clients.All.SendAsync(
                        "ReceiveOrderUpdate",
                        order.OrderID,
                        (int)newStatus,
                        newStatus.ToString(),
                        order.PickUpTime
                    );
                    Console.WriteLine($"✅ SignalR broadcast sent: Order {order.OrderID} -> {newStatus}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ SignalR broadcast failed: {ex.Message}");
                }

                return Json(new
                {
                    success = true,
                    message = $"Order status updated to {GetStatusDisplayName(newStatus)}"
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"EXCEPTION in UpdateStatus: {ex.Message}");
                Console.WriteLine($"Stack Trace: {ex.StackTrace}");
                return Json(new
                {
                    success = false,
                    message = "Error updating order status. Please try again."
                });
            }
        }

        // Helper method
        private string GetStatusDisplayName(OrderStatus status)
        {
            return status switch
            {
                OrderStatus.Pending => "Pending",
                OrderStatus.Preparing => "Preparing",
                OrderStatus.ReadyForPickup => "Ready for Pickup",
                OrderStatus.Completed => "Completed",
                OrderStatus.Cancelled => "Cancelled",
                _ => status.ToString()
            };
        }

        // GET: Get Navbar Statistics for AJAX updates
        public async Task<IActionResult> GetNavbarStats()
        {
            var today = DateTime.UtcNow.Date;

            var pendingOrders = await _context.Order
                .CountAsync(o => o.OrderStatus == OrderStatus.Pending);

            var todayOrders = await _context.Order
                .CountAsync(o => o.OrderDate == today);

            return Json(new
            {
                success = true,
                pendingOrders = pendingOrders,
                todayOrders = todayOrders
            });
        }

        // ==========================================
        // PRODUCTS MANAGEMENT SECTION
        // ==========================================

        public async Task<IActionResult> Products()
        {
            var products = await _context.Products
                .Include(p => p.Category)
                .Where(p => p.ProductID != null && p.ProductName != null && p.Category != null)
                .OrderBy(p => p.ProductName)
                .ToListAsync();

            var stats = await GetProductStats();
            ViewBag.TotalProducts = stats.TotalProducts;
            ViewBag.AvailableProducts = stats.AvailableProducts;
            ViewBag.OutOfStockProducts = stats.OutOfStockProducts;
            ViewBag.BestSellerProducts = stats.BestSellerProducts;
            var pendingOrders = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Pending).CountAsync();
            var preparingOrders = await _context.Order.Where(o => o.OrderStatus == OrderStatus.Preparing).CountAsync();
            var completedToday = await _context.Order
                .Where(o => o.OrderStatus == OrderStatus.Completed && o.OrderDate.Date == DateTime.UtcNow.Date)
                .CountAsync();

            // Pass stats to ViewBag and ViewData
            ViewBag.PendingOrders = pendingOrders;
            ViewBag.PreparingOrders = preparingOrders;
            ViewBag.CompletedToday = completedToday;

            // Also set in ViewData for layout
            ViewData["PendingOrders"] = pendingOrders;
            ViewData["TodayOrders"] = pendingOrders + preparingOrders;
            return View(products);
        }

        // AJAX: Get filtered products
        private async Task<List<Mini_Project.Models.Product>> GetFilteredProducts(string searchTerm, string status)
        {
            var query = _context.Products
                .Include(p => p.Category)
                .Where(p => p.ProductID != null && p.ProductName != null && p.Category != null)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                query = query.Where(p => p.ProductName.Contains(searchTerm) ||
                                        p.Category.CategoryName.Contains(searchTerm));
            }

            if (status != "all")
            {
                ProductStatus productStatus = status switch
                {
                    "Available" => ProductStatus.Available,
                    "OutOfStock" => ProductStatus.OutOfStock,
                    _ => ProductStatus.Available
                };

                query = query.Where(p => p.ProductStatus == productStatus);
            }

            return await query.OrderBy(p => p.ProductName).ToListAsync();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateProductStatus(string productId, string newStatus)
        {
            var product = await _context.Products.FindAsync(productId);

            if (product == null)
            {
                return Json(new { success = false, message = "Product not found" });
            }

            product.ProductStatus = newStatus switch
            {
                "Available" => ProductStatus.Available,
                "OutOfStock" => ProductStatus.OutOfStock,
                _ => product.ProductStatus
            };

            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }

        // Update GetProducts method to include badge filter
        [HttpGet]
        public async Task<IActionResult> GetProducts(string searchTerm = "", string status = "all",
    string categoryId = "all", string badge = "all")
        {
            var products = await GetFilteredProducts(searchTerm, status, categoryId, badge);
            var stats = await GetProductStats();

            var productsHtml = await this.RenderViewAsync("_ProductsListPartial", products, true);

            return Json(new
            {
                productsHtml = productsHtml,
                count = products.Count,
                totalProducts = stats.TotalProducts,
                availableProducts = stats.AvailableProducts,
                outOfStockProducts = stats.OutOfStockProducts,
                bestSellerProducts = stats.BestSellerProducts
            });
        }

        // Update GetFilteredProducts method to include badge filter
        // FIXED GetFilteredProducts - Replace in your StaffController.cs
        private async Task<List<Mini_Project.Models.Product>> GetFilteredProducts(
            string searchTerm, string status, string categoryId, string badge)
        {
            // Start with base query
            var query = _context.Products
                .Include(p => p.Category)
                .AsQueryable();

            // Apply search filter
            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                searchTerm = searchTerm.ToLower();
                query = query.Where(p =>
                    p.ProductName.ToLower().Contains(searchTerm) ||
                    (p.Category != null && p.Category.CategoryName.ToLower().Contains(searchTerm))
                );
            }

            // Apply status filter
            if (status != "all")
            {
                ProductStatus productStatus = status switch
                {
                    "Available" => ProductStatus.Available,
                    "OutOfStock" => ProductStatus.OutOfStock,
                    _ => ProductStatus.Available
                };

                query = query.Where(p => p.ProductStatus == productStatus);
            }

            // Apply category filter
            if (!string.IsNullOrEmpty(categoryId) && categoryId != "all")
            {
                query = query.Where(p => p.CategoryID == categoryId);
            }

            // Apply badge filter
            if (!string.IsNullOrEmpty(badge) && badge != "all")
            {
                if (badge == "None")
                {
                    query = query.Where(p => p.Badge == null);
                }
                else
                {
                    if (Enum.TryParse<Mini_Project.Models.ProductBadge>(badge, out var badgeEnum))
                    {
                        query = query.Where(p => p.Badge == badgeEnum);
                    }
                }
            }

            // Execute query and return results
            var products = await query
                .Where(p => p.ProductID != null && p.ProductName != null)
                .OrderBy(p => p.ProductName)
                .ToListAsync();

            return products;
        }

        // ==========================================
        // PROFILE SECTION
        // ==========================================

        public async Task<IActionResult> Profile()
        {
            var userId = HttpContext.Session.GetString("UserId");

            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var staff = await _context.Staffs.FirstOrDefaultAsync(s => s.UserID == userId);

            if (staff == null)
            {
                TempData["ErrorMessage"] = "Staff profile not found!";
                return RedirectToAction("Dashboard");
            }

            // CRITICAL: Pass profile picture to view
            ViewData["UserAvatar"] = staff.Profile ?? "";
            ViewData["UserName"] = staff.Name;

            return View(staff);
        }
        // POST: Staff/UploadProfilePicture
        [HttpPost]
        public async Task<IActionResult> UploadProfilePicture([FromBody] ProfilePictureUpload model)
        {
            try
            {
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "User not logged in" });
                }

                if (string.IsNullOrEmpty(model?.ImageData))
                {
                    return Json(new { success = false, message = "No image data provided" });
                }

                // Save image to file system
                var imageUrl = SaveImageToFile(userId, model.ImageData);

                if (string.IsNullOrEmpty(imageUrl))
                {
                    return Json(new { success = false, message = "Failed to save image" });
                }

                // Update database
                var staff = await _context.Staffs.FirstOrDefaultAsync(s => s.UserID == userId);
                if (staff != null)
                {
                    staff.Profile = imageUrl;
                    await _context.SaveChangesAsync();

                    // Update session
                    HttpContext.Session.SetString("ProfilePicture", imageUrl);
                    HttpContext.Session.SetString("UserAvatar", imageUrl);

                    // Update cookies if they exist
                    if (!string.IsNullOrEmpty(Request.Cookies["UserId"]))
                    {
                        var cookieOptions = new CookieOptions
                        {
                            Expires = DateTimeOffset.Now.AddDays(30),
                            HttpOnly = true,
                            Secure = false,
                            SameSite = SameSiteMode.Lax
                        };

                        Response.Cookies.Append("ProfilePicture", imageUrl, cookieOptions);
                    }

                    Console.WriteLine($"✓ Staff profile picture updated: {imageUrl}");
                }

                return Json(new
                {
                    success = true,
                    message = "Profile picture updated successfully",
                    imageUrl = imageUrl
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error uploading profile picture: {ex.Message}");
                return Json(new { success = false, message = ex.Message });
            }
        }

        // Helper method to save image to file
        private string? SaveImageToFile(string userId, string base64Image)
        {
            try
            {
                // Remove data:image/jpeg;base64, prefix
                var base64Data = base64Image;
                if (base64Image.Contains(","))
                {
                    base64Data = base64Image.Split(',')[1];
                }

                // Convert to bytes
                var imageBytes = Convert.FromBase64String(base64Data);

                // Create directory if not exists
                var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "profiles");
                if (!Directory.Exists(uploadsFolder))
                {
                    Directory.CreateDirectory(uploadsFolder);
                }

                // DELETE OLD PROFILE PICTURES FOR THIS USER
                var existingFiles = Directory.GetFiles(uploadsFolder, $"profile_{userId}_*.jpg");
                foreach (var file in existingFiles)
                {
                    try
                    {
                        System.IO.File.Delete(file);
                        Console.WriteLine($"✓ Deleted old profile picture: {Path.GetFileName(file)}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"⚠ Could not delete old file: {ex.Message}");
                    }
                }

                // Generate unique filename
                var fileName = $"profile_{userId}_{DateTime.Now:yyyyMMddHHmmss}.jpg";
                var filePath = Path.Combine(uploadsFolder, fileName);

                // Save file
                System.IO.File.WriteAllBytes(filePath, imageBytes);

                Console.WriteLine($"✓ Profile picture saved: {fileName}");

                // Return relative URL
                return $"/images/profiles/{fileName}";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error saving profile picture: {ex.Message}");
                return string.Empty;
            }
        }

        // Helper class for profile picture upload
        public class ProfilePictureUpload
        {
            public string? ImageData { get; set; }
        }
        [HttpPost]
        public async Task<IActionResult> UpdateStaffProfile(Staff model)
        {
            if (!ModelState.IsValid)
            {
                return View("Profile", model);
            }

            var staff = await _context.Staffs.FindAsync(model.UserID);

            if (staff == null)
            {
                TempData["ErrorMessage"] = "Staff profile not found!";
                return RedirectToAction("Profile");
            }

            // Update only editable fields
            staff.Name = model.Name;
            staff.Email = model.Email;
            staff.Phone = model.Phone;

            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        // ==========================================
        // HELPER METHODS
        // ==========================================

        // Status Validation
        // FIXED Status Validation - Replace in your StaffController.cs
        private bool IsValidStatusTransition(OrderStatus currentStatus, string newStatus)
        {
            // CRITICAL FIX: Handle both "ready" and "readyforpickup"
            var newStatusEnum = newStatus?.ToLower() switch
            {
                "preparing" => OrderStatus.Preparing,
                "ready" => OrderStatus.ReadyForPickup,              // Add this line
                "readyforpickup" => OrderStatus.ReadyForPickup,
                "completed" => OrderStatus.Completed,
                "cancelled" => OrderStatus.Cancelled,
                _ => currentStatus  // Return current if invalid
            };

            Console.WriteLine($"Validating transition: {currentStatus} -> {newStatusEnum}");

            var isValid = currentStatus switch
            {
                OrderStatus.Pending =>
                    newStatusEnum == OrderStatus.Preparing ||
                    newStatusEnum == OrderStatus.Cancelled,

                OrderStatus.Preparing =>
                    newStatusEnum == OrderStatus.ReadyForPickup ||
                    newStatusEnum == OrderStatus.Cancelled,

                OrderStatus.ReadyForPickup =>
                    newStatusEnum == OrderStatus.Completed ||
                    newStatusEnum == OrderStatus.Cancelled,

                OrderStatus.Completed => false,
                OrderStatus.Cancelled => false,
                _ => false
            };

            Console.WriteLine($"Transition valid: {isValid}");
            return isValid;
        }

        // Get filtered orders
        private async Task<List<Order>> GetFilteredOrders(string status = "all", int? take = null)
        {
            var query = _context.Order
                .Include(o => o.Customer)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                .AsQueryable();

            if (status != "all")
            {
                OrderStatus orderStatus = status.ToLower() switch
                {
                    "pending" => OrderStatus.Pending,
                    "preparing" => OrderStatus.Preparing,
                    "ready" => OrderStatus.ReadyForPickup,
                    "completed" => OrderStatus.Completed,
                    "cancelled" => OrderStatus.Cancelled,
                    _ => OrderStatus.Pending
                };

                query = query.Where(o => o.OrderStatus == orderStatus);
            }

            query = query.OrderByDescending(o => o.OrderDate)
                        .ThenByDescending(o => o.OrderTime);

            if (take.HasValue)
            {
                query = query.Take(take.Value);
            }

            return await query.ToListAsync();
        }

        // Get product statistics
        private async Task<ProductStats> GetProductStats()
        {
            return new ProductStats
            {
                TotalProducts = await _context.Products.CountAsync(),
                AvailableProducts = await _context.Products.Where(p => p.ProductStatus == ProductStatus.Available).CountAsync(),
                OutOfStockProducts = await _context.Products.Where(p => p.ProductStatus == ProductStatus.OutOfStock).CountAsync(),
                BestSellerProducts = await _context.Products.Where(p => p.Badge == ProductBadge.BestSeller).CountAsync()
            };
        }

        // ==========================================
        // PRODUCT DETAILS SECTION - ADD TO StaffController.cs
        // ==========================================

        // Add this to your StaffController.cs
        public async Task<IActionResult> ProductDetails(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                TempData["ErrorMessage"] = "Product ID is required!";
                return RedirectToAction("Products");
            }

            var product = await _context.Products
                .Include(p => p.Category)
                .Include(p => p.OrderedItems)
                    .ThenInclude(oi => oi.Order)
                .Include(p => p.InventoryTransactions)
                .FirstOrDefaultAsync(p => p.ProductID == id);

            if (product == null)
            {
                TempData["ErrorMessage"] = "Product not found!";
                return RedirectToAction("Products");
            }

            return View(product);
        }
        // PASSWORD CHANGE SECTION
        // ==========================================

        [HttpPost]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
        {
            try
            {
                var userId = HttpContext.Session.GetString("UserId");

                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "User session expired. Please login again." });
                }

                var staff = await _context.Staffs.FirstOrDefaultAsync(s => s.UserID == userId);

                if (staff == null)
                {
                    return Json(new { success = false, message = "Staff member not found!" });
                }

                // DEBUG: Log the passwords (remove this after testing)
                Console.WriteLine($"Stored Password: {staff.Password}");
                Console.WriteLine($"Entered Current Password: {request.CurrentPassword}");

                // Verify current password using BCrypt (if you're using hashing)
                bool isPasswordCorrect = BCrypt.Net.BCrypt.Verify(request.CurrentPassword, staff.Password);

                if (!isPasswordCorrect)
                {
                    return Json(new { success = false, message = "Current password is incorrect!" });
                }

                // Validate new password
                if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
                {
                    return Json(new { success = false, message = "New password must be at least 6 characters long!" });
                }

                if (request.NewPassword != request.ConfirmPassword)
                {
                    return Json(new { success = false, message = "New password and confirmation do not match!" });
                }

                // Don't allow same password
                if (BCrypt.Net.BCrypt.Verify(request.NewPassword, staff.Password))
                {
                    return Json(new { success = false, message = "New password must be different from current password!" });
                }

                // Hash and update password
                staff.Password = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "Password changed successfully!" });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error changing password: {ex.Message}");
                Console.WriteLine($"Stack Trace: {ex.StackTrace}");
                return Json(new { success = false, message = "An error occurred while changing password. Please try again." });
            }
        }

        // Helper class for password change request
        public class ChangePasswordRequest
        {
            public string CurrentPassword { get; set; }
            public string NewPassword { get; set; }
            public string ConfirmPassword { get; set; }
        }

        // Helper Classes
        public class UpdateStatusRequest
        {
            public string OrderId { get; set; }
            public string NewStatus { get; set; }
        }

        public class ProductStats
        {
            public int TotalProducts { get; set; }
            public int AvailableProducts { get; set; }
            public int OutOfStockProducts { get; set; }
            public int BestSellerProducts { get; set; }
        }
    }
}