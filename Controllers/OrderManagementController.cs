using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Hubs;
using Mini_Project.Models;
using Mini_Project.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Mini_Project.Controllers
{
    public class OrderManagementController : BaseAuthController
    {
        private readonly DB _context;
        private readonly IHubContext<OrderHub> _hubContext;
        private readonly EmailService _emailService;
        private readonly ICompositeViewEngine _viewEngine; 
        private readonly ITempDataProvider _tempDataProvider;


        public OrderManagementController(
            DB context,
            IHubContext<OrderHub> hubContext,
            EmailService emailService,
            ICompositeViewEngine viewEngine, 
            ITempDataProvider tempDataProvider) 
        {
            _context = context;
            _hubContext = hubContext;
            _emailService = emailService;
            _viewEngine = viewEngine; 
            _tempDataProvider = tempDataProvider; 
            RequiredRole = "Administrator";
        }


        // GET: Order Management Dashboard
        public async Task<IActionResult> OrderManagement(
            string startDate = "",
            string endDate = "")
        {
            // Build the query with date filters
            IQueryable<Order> query = _context.Order
                .Include(o => o.Customer)
                .Include(o => o.Staff)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                .Include(o => o.Payments);

            // Apply date filters if provided
            if (!string.IsNullOrEmpty(startDate) && DateTime.TryParse(startDate, out DateTime parsedStartDate))
            {
                parsedStartDate = parsedStartDate.Date;
                query = query.Where(o => o.OrderDate >= parsedStartDate);
            }

            if (!string.IsNullOrEmpty(endDate) && DateTime.TryParse(endDate, out DateTime parsedEndDate))
            {
                parsedEndDate = parsedEndDate.Date.AddDays(1).AddTicks(-1);
                query = query.Where(o => o.OrderDate <= parsedEndDate);
            }

            // Apply ordering
            query = query.OrderByDescending(o => o.OrderDate)
                        .ThenByDescending(o => o.OrderTime);

            var orders = await query.ToListAsync();

            // Get statistics WITH date filters
            var statistics = await GetOrderStatisticsAsync(startDate, endDate);
            var viewModel = new OrderManagementViewModel
            {
                Orders = orders,
                Statistics = statistics
            };

            // Update session variables for navbar stats (always use unfiltered for navbar)
            var today = DateTime.UtcNow.Date;
            var todayOrders = await _context.Order.CountAsync(o => o.OrderDate.Date == today);
            HttpContext.Session.SetInt32("PendingOrders", statistics.PendingOrders);
            HttpContext.Session.SetInt32("TodayOrders", todayOrders);

            // Store date filters in ViewData for the view
            ViewData["StartDate"] = startDate;
            ViewData["EndDate"] = endDate;

            return View(viewModel);
        }

        // GET: Order Details Page
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return NotFound();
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
                return NotFound();
            }

            return View(order);
        }

        // GET: Invoice Page
        public async Task<IActionResult> Invoice(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return NotFound();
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
                return NotFound();
            }

            // Calculate subtotal with grouping logic (same as in the view)
            decimal subtotal = 0;
            if (order.OrderedItems != null && order.OrderedItems.Any())
            {
                // Group items by GroupID (same logic as in the view)
                var groupedItems = order.OrderedItems
                    .GroupBy(item => item.GroupID ?? item.OrderItemID)
                    .Select(g => new
                    {
                        MainItem = g.First(),
                        Toppings = g.Skip(1).ToList()
                    })
                    .ToList();

                foreach (var group in groupedItems)
                {
                    // Add main item
                    subtotal += group.MainItem.Quantity * group.MainItem.UnitPrice;

                    // Add toppings if any
                    if (group.Toppings != null)
                    {
                        foreach (var topping in group.Toppings)
                        {
                            subtotal += topping.Quantity * topping.UnitPrice;
                        }
                    }
                }
            }

            // Calculate tax (6%)
            decimal taxAmount = Math.Round(subtotal * 0.06m, 2);
            decimal grandTotal = subtotal + taxAmount;

            ViewBag.Subtotal = subtotal;
            ViewBag.Tax = taxAmount;
            ViewBag.GrandTotal = grandTotal;

            return View(order);
        }

        // POST: Update Order Status - STRING BASED VERSION
        [HttpPost]
        public async Task<IActionResult> UpdateStatus([FromBody] UpdateStatusRequest request)
        {
            try
            {
                Console.WriteLine($"Received update request - OrderId: {request.OrderId}, NewStatus: {request.NewStatus}");

                if (string.IsNullOrEmpty(request.OrderId))
                {
                    return Json(new { success = false, message = "Order ID is required" });
                }

                // Find the order first
                var order = await _context.Order
                    .FirstOrDefaultAsync(o => o.OrderID == request.OrderId);

                if (order == null)
                {
                    return Json(new { success = false, message = "Order not found" });
                }

                // Convert string to OrderStatus enum
                OrderStatus newStatus;
                switch (request.NewStatus?.ToLower())
                {
                    case "preparing":
                        newStatus = OrderStatus.Preparing;
                        break;
                    case "readyforpickup":
                        newStatus = OrderStatus.ReadyForPickup;
                        break;
                    case "completed":
                        newStatus = OrderStatus.Completed;
                        break;
                    case "cancelled":
                        newStatus = OrderStatus.Cancelled;
                        break;
                    default:
                        return Json(new { success = false, message = "Invalid status provided" });
                }

                Console.WriteLine($"Updating order {order.OrderID} from {order.OrderStatus} to {newStatus}");

                // Update order status
                order.OrderStatus = newStatus;

                // If order is completed, ensure payment is also completed
                if (newStatus == OrderStatus.Completed)
                {
                    var payment = await _context.Payment
                        .FirstOrDefaultAsync(p => p.OrderID == request.OrderId);

                    if (payment != null)
                    {
                        payment.PaymentStatus = PaymentStatus.Completed;
                        Console.WriteLine($"Updated payment status to Completed for order {request.OrderId}");
                    }
                }

                // Save changes to database
                int changes = await _context.SaveChangesAsync();
                Console.WriteLine($"Database changes saved: {changes} rows affected");

                // ✅ CRITICAL FIX: Send SignalR update with 4 parameters
                if (_hubContext != null)
                {
                    Console.WriteLine($"✅ HubContext is available. Sending SignalR update for order {request.OrderId}");

                    // Send to specific order group (customer's tracking page)
                    await _hubContext.Clients.Group($"Order_{request.OrderId}")
                        .SendAsync("ReceiveOrderUpdate",
                            request.OrderId,                      // orderId
                            (int)newStatus,                       // status (int)
                            newStatus.ToString(),                 // statusName (string)
                            order.PickUpTime ?? "ASAP");          // pickUpTime

                    Console.WriteLine($"✅ SignalR sent to group Order_{request.OrderId}");

                    // Also broadcast to all admin panels
                    await _hubContext.Clients.All
                        .SendAsync("ReceiveOrderUpdate",
                            request.OrderId,
                            (int)newStatus,
                            newStatus.ToString(),
                            order.PickUpTime ?? "ASAP");

                    Console.WriteLine($"✅ SignalR broadcasted to all clients");
                }
                else
                {
                    Console.WriteLine("❌ ERROR: _hubContext is NULL!");
                }

                // Update session variables after status change
                await UpdateSessionStatisticsAsync();

                return Json(new
                {
                    success = true,
                    message = $"Order status successfully updated to {newStatus}"
                });
            }
            catch (Exception ex)
            {
                // Log the actual error for debugging
                Console.WriteLine($"❌ Error updating order status: {ex.Message}");
                Console.WriteLine($"Inner exception: {ex.InnerException?.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                return Json(new
                {
                    success = false,
                    message = $"Error updating order status. Please try again."
                });
            }
        }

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
                        .ThenInclude(oi => oi.Product)
                    .Include(o => o.Payments);

                // Apply date filters if provided
                if (!string.IsNullOrEmpty(startDate) && DateTime.TryParse(startDate, out DateTime parsedStartDate))
                {
                    // If we have date only (no time), set to start of day
                    parsedStartDate = parsedStartDate.Date;
                    query = query.Where(o => o.OrderDate >= parsedStartDate);
                }

                if (!string.IsNullOrEmpty(endDate) && DateTime.TryParse(endDate, out DateTime parsedEndDate))
                {
                    // Set to end of day
                    parsedEndDate = parsedEndDate.Date.AddDays(1).AddTicks(-1);
                    query = query.Where(o => o.OrderDate <= parsedEndDate);
                }

                // Apply status filter if provided
                if (!string.IsNullOrEmpty(status) && status != "all")
                {
                    // Map string status to enum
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
                    "customername" => sortDirection == "asc" ? query.OrderBy(o => o.Customer != null ? o.Customer.Name : "") : query.OrderByDescending(o => o.Customer != null ? o.Customer.Name : ""),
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
                // Log error and return empty result
                Console.WriteLine($"Error in SearchOrders: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return PartialView("_OrderManagementTablePartial", new List<Order>());
            }
        }

        // GET: Get Navbar Statistics for AJAX updates
        public async Task<IActionResult> GetNavbarStats()
        {
            var today = DateTime.UtcNow.Date;

            var pendingOrders = await _context.Order
                .CountAsync(o => o.OrderStatus == OrderStatus.Pending);

            var todayOrders = await _context.Order
                .CountAsync(o => o.OrderDate.Date == today);  // Added .Date

            return Json(new
            {
                success = true,
                pendingOrders = pendingOrders,
                todayOrders = todayOrders
            });
        }

        // GET: Get filtered statistics based on current filters
        public async Task<IActionResult> GetFilteredStatistics(
            string startDate = "",
            string endDate = "",
            string status = "")
        {
            try
            {
                IQueryable<Order> query = _context.Order;

                // Apply date filters if provided
                if (!string.IsNullOrEmpty(startDate) && DateTime.TryParse(startDate, out DateTime parsedStartDate))
                {
                    parsedStartDate = parsedStartDate.Date;
                    query = query.Where(o => o.OrderDate >= parsedStartDate);
                }

                if (!string.IsNullOrEmpty(endDate) && DateTime.TryParse(endDate, out DateTime parsedEndDate))
                {
                    parsedEndDate = parsedEndDate.Date.AddDays(1).AddTicks(-1);
                    query = query.Where(o => o.OrderDate <= parsedEndDate);
                }

                // Apply status filter if provided and not "all"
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

                var today = DateTime.UtcNow.Date;

                var statistics = new
                {
                    TotalOrders = await query.CountAsync(),
                    PendingOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Pending),
                    PreparingOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Preparing),
                    ReadyOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.ReadyForPickup),
                    CompletedToday = await query.CountAsync(o =>
                        o.OrderStatus == OrderStatus.Completed && o.OrderDate.Date == today),
                    CompletedOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Completed),
                    CancelledOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Cancelled)
                };

                return Json(new
                {
                    success = true,
                    totalOrders = statistics.TotalOrders,
                    pendingOrders = statistics.PendingOrders,
                    preparingOrders = statistics.PreparingOrders,
                    readyOrders = statistics.ReadyOrders,
                    completedToday = statistics.CompletedToday,
                    completedOrders = statistics.CompletedOrders,
                    cancelledOrders = statistics.CancelledOrders
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error getting filtered statistics: {ex.Message}");
                return Json(new { success = false, message = "Error loading statistics" });
            }
        }

        private async Task<OrderStatistics> GetOrderStatisticsAsync(
            string startDate = "",
            string endDate = "")
        {
            IQueryable<Order> query = _context.Order;

            // Apply date filters if provided
            if (!string.IsNullOrEmpty(startDate) && DateTime.TryParse(startDate, out DateTime parsedStartDate))
            {
                parsedStartDate = parsedStartDate.Date;
                query = query.Where(o => o.OrderDate >= parsedStartDate);
            }

            if (!string.IsNullOrEmpty(endDate) && DateTime.TryParse(endDate, out DateTime parsedEndDate))
            {
                parsedEndDate = parsedEndDate.Date.AddDays(1).AddTicks(-1);
                query = query.Where(o => o.OrderDate <= parsedEndDate);
            }

            var today = DateTime.UtcNow.Date;

            // Use the filtered query for all statistics
            var totalOrders = await query.CountAsync();
            var pendingOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Pending);
            var preparingOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Preparing);
            var readyOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.ReadyForPickup);

            // For completed today, we need to check if within date range AND today
            var completedTodayQuery = query.Where(o =>
                o.OrderStatus == OrderStatus.Completed &&
                o.OrderDate.Date == today);

            var completedToday = await completedTodayQuery.CountAsync();
            var completedOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Completed);
            var cancelledOrders = await query.CountAsync(o => o.OrderStatus == OrderStatus.Cancelled);

            // For revenue today, need to filter payments by order date
            var revenueToday = await _context.Payment
                .Join(query, // Join with filtered orders
                    p => p.OrderID,
                    o => o.OrderID,
                    (p, o) => p)
                .Where(p => p.PaymentDate.Date == today && p.PaymentStatus == PaymentStatus.Completed)
                .SumAsync(p => (decimal?)p.AmountPaid) ?? 0;

            return new OrderStatistics
            {
                TotalOrders = totalOrders,
                PendingOrders = pendingOrders,
                PreparingOrders = preparingOrders,
                ReadyOrders = readyOrders,
                CompletedToday = completedToday,
                CompletedOrders = completedOrders,
                CancelledOrders = cancelledOrders,
                TotalRevenueToday = revenueToday
            };
        }

        private async Task UpdateSessionStatisticsAsync()
        {
            var today = DateTime.UtcNow.Date;

            var pendingOrders = await _context.Order
                .CountAsync(o => o.OrderStatus == OrderStatus.Pending);

            var todayOrders = await _context.Order
                .CountAsync(o => o.OrderDate.Date == today);  // Added .Date

            HttpContext.Session.SetInt32("PendingOrders", pendingOrders);
            HttpContext.Session.SetInt32("TodayOrders", todayOrders);
        }

        public class SendInvoiceRequest
        {
            public string OrderId { get; set; }
            public string CustomerEmail { get; set; }
            public string CustomerName { get; set; }
        }

        // Add this method to your OrderManagementController class
        [HttpPost]
        public async Task<IActionResult> SendInvoiceEmail([FromBody] SendInvoiceRequest request)
        {
            try
            {
                if (string.IsNullOrEmpty(request.OrderId) || string.IsNullOrEmpty(request.CustomerEmail))
                {
                    return Json(new { success = false, message = "Order ID and customer email are required." });
                }

                // Find the order
                var order = await _context.Order
                    .Include(o => o.Customer)
                    .Include(o => o.Staff)
                    .Include(o => o.OrderedItems)
                        .ThenInclude(oi => oi.Product)
                    .Include(o => o.Payments)
                    .FirstOrDefaultAsync(o => o.OrderID == request.OrderId);

                if (order == null)
                {
                    return Json(new { success = false, message = "Order not found." });
                }

                // Calculate subtotal with grouping for email invoice
                decimal subtotal = 0;
                if (order.OrderedItems != null && order.OrderedItems.Any())
                {
                    var groupedItems = order.OrderedItems
                        .GroupBy(item => item.GroupID ?? item.OrderItemID)
                        .Select(g => new
                        {
                            MainItem = g.First(),
                            Toppings = g.Skip(1).ToList()
                        })
                        .ToList();

                    foreach (var group in groupedItems)
                    {
                        subtotal += group.MainItem.Quantity * group.MainItem.UnitPrice;
                        if (group.Toppings != null)
                        {
                            foreach (var topping in group.Toppings)
                            {
                                subtotal += topping.Quantity * topping.UnitPrice;
                            }
                        }
                    }
                }

                // Calculate tax (6%)
                decimal taxAmount = Math.Round(subtotal * 0.06m, 2);
                decimal grandTotal = subtotal + taxAmount;

                // Update ViewBag for the invoice generation
                ViewBag.Subtotal = subtotal;
                ViewBag.Tax = taxAmount;
                ViewBag.GrandTotal = grandTotal;

                // Generate the invoice HTML content
                string invoiceHtml = await GenerateInvoiceHtml(order);

                // Use the EmailService to send the invoice email with PDF attachment
                await _emailService.SendInvoiceEmail(
                    request.CustomerEmail,
                    request.CustomerName,
                    request.OrderId,
                    grandTotal, // Use the calculated grand total with tax
                    order.OrderDate,
                    order.OrderTime,
                    invoiceHtml);

                return Json(new
                {
                    success = true,
                    message = $"Invoice PDF sent to {request.CustomerEmail}"
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error sending invoice email: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return Json(new
                {
                    success = false,
                    message = $"Error sending email: {ex.Message}"
                });
            }
        }

        private async Task<string> GenerateInvoiceHtml(Order order)
        {
            try
            {
                // Create a ViewDataDictionary with the order model
                var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
                {
                    Model = order
                };

                // Add the base URL to ViewData for image paths
                var request = HttpContext.Request;
                var baseUrl = $"{request.Scheme}://{request.Host}";
                viewData["BaseUrl"] = baseUrl;

                // Calculate subtotal for email invoice (same logic)
                decimal subtotal = 0;
                if (order.OrderedItems != null && order.OrderedItems.Any())
                {
                    var groupedItems = order.OrderedItems
                        .GroupBy(item => item.GroupID ?? item.OrderItemID)
                        .Select(g => new
                        {
                            MainItem = g.First(),
                            Toppings = g.Skip(1).ToList()
                        })
                        .ToList();

                    foreach (var group in groupedItems)
                    {
                        subtotal += group.MainItem.Quantity * group.MainItem.UnitPrice;
                        if (group.Toppings != null)
                        {
                            foreach (var topping in group.Toppings)
                            {
                                subtotal += topping.Quantity * topping.UnitPrice;
                            }
                        }
                    }
                }

                // Calculate tax (6%)
                decimal taxAmount = Math.Round(subtotal * 0.06m, 2);
                decimal grandTotal = subtotal + taxAmount;

                // Add tax calculations to ViewData
                viewData["Subtotal"] = subtotal;
                viewData["Tax"] = taxAmount;
                viewData["GrandTotal"] = grandTotal;

                // Create action context
                var actionContext = new ActionContext(HttpContext, RouteData, new ActionDescriptor());

                // Find the invoice view
                var viewResult = _viewEngine.FindView(actionContext, "Invoice", false);

                if (!viewResult.Success)
                {
                    throw new Exception($"Invoice view not found. Searched locations: {string.Join(", ", viewResult.SearchedLocations)}");
                }

                // Create temp data dictionary
                var tempData = new TempDataDictionary(HttpContext, _tempDataProvider);

                // Render the view to string
                using (var sw = new StringWriter())
                {
                    var viewContext = new ViewContext(
                        actionContext,
                        viewResult.View,
                        viewData,
                        tempData,
                        sw,
                        new HtmlHelperOptions()
                    );

                    await viewResult.View.RenderAsync(viewContext);
                    var html = sw.ToString();

                    // Replace relative paths with absolute URLs for PDF generation
                    html = html.Replace("src=\"/images/", $"src=\"{baseUrl}/images/");

                    return html;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating invoice HTML: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                throw;
            }
        }
    }
}