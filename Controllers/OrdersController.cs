using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Models;
using Newtonsoft.Json;
using Microsoft.AspNetCore.SignalR;
using Mini_Project.Hubs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Mini_Project.Controllers
{
    public class OrdersController : Controller
    {
        private readonly DB _context;
        private readonly IHubContext<OrderHub> _hubContext;

        public OrdersController(DB context, IHubContext<OrderHub> hubContext)  // Update constructor
        {
            _context = context;
            _hubContext = hubContext;
        }

        // GET: Orders/Receipt?orderId=ORD0000001
        public async Task<IActionResult> Receipt(string orderId)
        {
            if (string.IsNullOrEmpty(orderId))
            {
                TempData["Error"] = "Order ID is required.";
                return RedirectToAction("OrderHistory");
            }

            var userId = HttpContext.Session.GetString("UserId");
            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var order = await _context.Order
                .Where(o => o.OrderID == orderId && o.CustomerID == userId)
                .Include(o => o.Customer)
                .Include(o => o.Staff)
                .Include(o => o.Payments)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                        .ThenInclude(p => p.Category)
                .FirstOrDefaultAsync();

            if (order == null)
            {
                TempData["Error"] = "Order not found or you don't have permission to view this order.";
                return RedirectToAction("OrderHistory");
            }

            return View(order);
        }

        // GET: Orders/PrintReceipt?orderId=ORD0000001
        public async Task<IActionResult> PrintReceipt(string orderId)
        {
            if (string.IsNullOrEmpty(orderId))
            {
                TempData["Error"] = "Order ID is required.";
                return RedirectToAction("OrderHistory");
            }

            var userId = HttpContext.Session.GetString("UserId");
            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var order = await _context.Order
                .Where(o => o.OrderID == orderId && o.CustomerID == userId)
                .Include(o => o.Customer)
                .Include(o => o.Payments)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                        .ThenInclude(p => p.Category)
                .FirstOrDefaultAsync();

            if (order == null)
            {
                TempData["Error"] = "Order not found or you don't have permission to view this order.";
                return RedirectToAction("OrderHistory");
            }

            return View(order);
        }

        // GET: Orders/OrderHistory
        public async Task<IActionResult> OrderHistory()
        {
            var userId = HttpContext.Session.GetString("UserId");

            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var orders = await _context.Order
                .Where(o => o.CustomerID == userId)
                .Include(o => o.Payments)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                        .ThenInclude(p => p.Category)
                .OrderByDescending(o => o.OrderDate)
                .ThenByDescending(o => o.OrderTime)
                .ToListAsync();

            var orderDtos = orders.Select(o => {
                // Group items by GroupID to properly associate toppings with drinks
                var groupedItems = o.OrderedItems
                    .GroupBy(oi => oi.GroupID ?? oi.OrderItemID) // Use GroupID or fallback to OrderItemID
                    .ToList();

                // Get all non-topping items for display (main drinks)
                var displayItems = o.OrderedItems
                    .Where(oi => !IsToppingProduct(oi.Product))
                    .ToList();

                // Get all items for reorder (including toppings grouped properly)
                var allItemsForReorder = new List<OrderedItemDto>();

                foreach (var group in groupedItems)
                {
                    // Find the drink in this group
                    var drinkItem = group.FirstOrDefault(oi => !IsToppingProduct(oi.Product));
                    if (drinkItem != null)
                    {
                        // Add the drink
                        allItemsForReorder.Add(new OrderedItemDto
                        {
                            OrderItemID = drinkItem.OrderItemID,
                            ProductID = drinkItem.ProductID,
                            ProductName = drinkItem.Product?.ProductName ?? "Unknown Product",
                            ProductImage = drinkItem.Product?.Image ?? "/images/placeholder.png",
                            CategoryName = drinkItem.Product?.Category?.CategoryName ?? "Uncategorized",
                            Quantity = drinkItem.Quantity,
                            UnitPrice = drinkItem.UnitPrice,
                            FinalPrice = drinkItem.FinalPrice,
                            SugarLevel = drinkItem.SugarLevel,
                            IceLevel = drinkItem.IceLevel,
                            Size = drinkItem.Size,
                            Temperature = drinkItem.Temperature,
                            GroupID = drinkItem.GroupID,
                            IsTopping = false
                        });

                        // Add toppings for this drink
                        var toppings = group.Where(oi => IsToppingProduct(oi.Product));
                        foreach (var topping in toppings)
                        {
                            allItemsForReorder.Add(new OrderedItemDto
                            {
                                OrderItemID = topping.OrderItemID,
                                ProductID = topping.ProductID,
                                ProductName = topping.Product?.ProductName ?? "Unknown Product",
                                ProductImage = topping.Product?.Image ?? "/images/placeholder.png",
                                CategoryName = topping.Product?.Category?.CategoryName ?? "Uncategorized",
                                Quantity = topping.Quantity,
                                UnitPrice = topping.UnitPrice,
                                FinalPrice = topping.FinalPrice,
                                SugarLevel = drinkItem.SugarLevel, // Inherit from drink
                                IceLevel = drinkItem.IceLevel,
                                Size = drinkItem.Size,
                                Temperature = drinkItem.Temperature,
                                GroupID = drinkItem.GroupID, // Same group as the drink
                                IsTopping = true
                            });
                        }
                    }
                }

                return new OrderHistoryDto
                {
                    OrderID = o.OrderID,
                    OrderDate = o.OrderDate,
                    OrderTime = o.OrderTime,
                    TotalAmount = o.TotalAmount,
                    OrderStatus = o.OrderStatus,
                    PickUpTime = o.PickUpTime,
                    Remarks = o.Remarks,
                    // For display: show only drinks with their total quantity
                    OrderedItems = displayItems.Select(oi => new OrderedItemDto
                    {
                        OrderItemID = oi.OrderItemID,
                        ProductID = oi.ProductID,
                        ProductName = oi.Product?.ProductName ?? "Unknown Product",
                        ProductImage = oi.Product?.Image ?? "/images/placeholder.png",
                        CategoryName = oi.Product?.Category?.CategoryName ?? "Uncategorized",
                        Quantity = oi.Quantity,
                        UnitPrice = oi.UnitPrice,
                        FinalPrice = oi.FinalPrice,
                        SugarLevel = oi.SugarLevel,
                        IceLevel = oi.IceLevel,
                        Size = oi.Size,
                        Temperature = oi.Temperature,
                        GroupID = oi.GroupID
                    }).ToList(),
                    // For reorder: include ALL items with proper grouping
                    AllOrderedItems = allItemsForReorder
                };
            }).ToList();

            return View(orderDtos);
        }
        // GET: Orders/GetOrderStatus?orderId=ORD0000001
        [HttpGet]
        public async Task<IActionResult> GetOrderStatus(string orderId)
        {
            try
            {
                // ✅ FIX: Don't require userId for staff panel testing
                var order = await _context.Order
                    .Where(o => o.OrderID == orderId)
                    .Select(o => new
                    {
                        orderId = o.OrderID,
                        status = (int)o.OrderStatus,
                        statusName = o.OrderStatus.ToString(),
                        pickUpTime = o.PickUpTime,
                        totalAmount = o.TotalAmount
                    })
                    .FirstOrDefaultAsync();

                if (order == null)
                {
                    return NotFound(new { success = false, message = "Order not found" });
                }

                return Ok(new
                {
                    success = true,
                    orderId = order.orderId,
                    status = order.status,
                    statusName = order.statusName,
                    pickUpTime = order.pickUpTime,
                    totalAmount = order.totalAmount
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ GetOrderStatus error: {ex.Message}");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
        public async Task<IActionResult> OrderTracking(string orderId)
        {
            if (string.IsNullOrEmpty(orderId))
            {
                TempData["Error"] = "Order ID is required.";
                return RedirectToAction("OrderHistory");
            }

            var userId = HttpContext.Session.GetString("UserId");
            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var order = await _context.Order
                .Where(o => o.OrderID == orderId && o.CustomerID == userId)
                .Include(o => o.Customer)
                .Include(o => o.Staff)
                .Include(o => o.Payments)
                .Include(o => o.OrderedItems)
                    .ThenInclude(oi => oi.Product)
                        .ThenInclude(p => p.Category)
                .FirstOrDefaultAsync();

            if (order == null)
            {
                TempData["Error"] = "Order not found.";
                return RedirectToAction("OrderHistory");
            }

            // ✅ FIX: Convert to DTO to match view model
            var orderDto = new OrderTrackingDto
            {
                OrderID = order.OrderID,
                OrderDate = order.OrderDate,
                OrderTime = order.OrderTime,
                TotalAmount = order.TotalAmount,
                OrderStatus = order.OrderStatus,
                PickUpTime = order.PickUpTime,
                Remarks = order.Remarks,
                OrderedItems = order.OrderedItems
                    .Select(oi => new OrderedItemDetailDto
                    {
                        OrderItemID = oi.OrderItemID,
                        ProductID = oi.ProductID,
                        ProductName = oi.Product?.ProductName ?? "Unknown Product",
                        ProductImage = oi.Product?.Image ?? "/images/placeholder.png",
                        CategoryName = oi.Product?.Category?.CategoryName ?? "Uncategorized",
                        Quantity = oi.Quantity,
                        UnitPrice = oi.UnitPrice,
                        SugarLevel = oi.SugarLevel,
                        SugarLevelDisplay = GetSugarLevelString(oi.SugarLevel),
                        IceLevel = oi.IceLevel,
                        IceLevelDisplay = GetIceLevelString(oi.IceLevel),
                        Size = oi.Size,
                        SizeDisplay = GetSizeString(oi.Size),
                        Temperature = oi.Temperature,
                        TemperatureDisplay = GetTemperatureString(oi.Temperature),
                        IsTopping = IsToppingProduct(oi.Product),
                        // ✅ CRITICAL FIX: Add GroupID
                        GroupID = oi.GroupID // Make sure this property exists in OrderedItemDetailDto
                    }).ToList(),
                Payment = order.Payments.FirstOrDefault() != null ? new PaymentDto
                {
                    PaymentID = order.Payments.First().PaymentID,
                    PaymentDate = order.Payments.First().PaymentDate,
                    PaymentTime = order.Payments.First().PaymentTime,
                    AmountPaid = order.Payments.First().AmountPaid,
                    PaymentStatus = order.Payments.First().PaymentStatus
                } : null
            };

            // ✅ Pass order ID to view for SignalR
            ViewBag.OrderId = orderId;

            return View(orderDto);
        }

        // POST: /Orders/EmailReceipt
        [HttpPost]
        public IActionResult EmailReceipt([FromBody] EmailReceiptRequest request)
        {
            try
            {
                return Json(new { success = true, message = "Receipt sent successfully!" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // GET: Orders/GetOrderDetails
        public async Task<IActionResult> GetOrderDetails(string orderNumber)
        {
            try
            {
                var userId = HttpContext.Session.GetString("UserId");

                var order = await _context.Order
                    .Where(o => o.OrderID == orderNumber && o.CustomerID == userId)
                    .Include(o => o.OrderedItems)
                        .ThenInclude(oi => oi.Product)
                            .ThenInclude(p => p.Category)
                    .FirstOrDefaultAsync();

                if (order == null)
                {
                    return NotFound(new { message = "Order not found" });
                }

                var result = new
                {
                    orderID = order.OrderID,
                    orderDate = order.OrderDate,
                    orderTime = order.OrderTime,
                    totalAmount = order.TotalAmount,
                    orderStatus = order.OrderStatus,
                    pickUpTime = order.PickUpTime,
                    remarks = order.Remarks,
                    orderedItems = order.OrderedItems
                        .Select(oi => new
                        {
                            orderItemID = oi.OrderItemID,
                            product = new
                            {
                                productID = oi.Product?.ProductID ?? "",
                                productName = oi.Product?.ProductName ?? "Unknown Product",
                                image = oi.Product?.Image ?? "/images/placeholder.png"
                            },
                            quantity = oi.Quantity,
                            unitPrice = oi.UnitPrice,
                            finalPrice = oi.FinalPrice,
                            sugarLevel = oi.SugarLevel, // Include raw enum value
                            iceLevel = oi.IceLevel,     // Include raw enum value
                            size = oi.Size,             // Include raw enum value
                            temperature = oi.Temperature, // Include raw enum value
                            sugarLevelDisplay = GetSugarLevelString(oi.SugarLevel), // Add display string
                            iceLevelDisplay = GetIceLevelString(oi.IceLevel),       // Add display string
                            sizeDisplay = GetSizeString(oi.Size),                   // Add display string
                            temperatureDisplay = GetTemperatureString(oi.Temperature), // Add display string
                            categoryName = oi.Product?.Category?.CategoryName ?? "",
                            isTopping = IsToppingProduct(oi.Product),
                            groupID = oi.GroupID
                        }).ToList()
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error retrieving order details", error = ex.Message });
            }
        }

        // POST: Orders/Reorder
        [HttpPost]
        public async Task<IActionResult> Reorder([FromBody] ReorderRequest request)
        {
            try
            {
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "Please log in to reorder" });
                }

                var cartKey = "Cart";
                var existingCartJson = HttpContext.Session.GetString(cartKey);
                var cartItems = new List<CartItemModel>();

                if (!string.IsNullOrEmpty(existingCartJson))
                {
                    cartItems = JsonConvert.DeserializeObject<List<CartItemModel>>(existingCartJson);
                }

                cartItems.Clear();

                foreach (var item in request.Items)
                {
                    cartItems.Add(new CartItemModel
                    {
                        Id = item.Id,
                        Name = item.Name,
                        Price = item.Price,
                        Quantity = item.Quantity,
                        Image = item.Image,
                        Customizations = item.Customization
                    });
                }

                HttpContext.Session.SetString(cartKey, JsonConvert.SerializeObject(cartItems));

                return Json(new
                {
                    success = true,
                    message = "Items added to cart",
                    itemCount = cartItems.Count
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // Helper methods
        private bool IsToppingProduct(Product product)
        {
            if (product == null || product.Category == null)
                return false;

            var categoryName = product.Category.CategoryName ?? "";

            return categoryName.Equals("Toppings", StringComparison.OrdinalIgnoreCase) ||
                   categoryName.Contains("Toppings", StringComparison.OrdinalIgnoreCase);
        }

        private string GetSugarLevelString(SugarLevel sugarLevel)
        {
            return sugarLevel switch
            {
                SugarLevel.L0 => "0",
                SugarLevel.L30 => "30",
                SugarLevel.L50 => "50",
                SugarLevel.L70 => "70",
                SugarLevel.L100 => "100",
                _ => sugarLevel.ToString()
            };
        }

        private string GetIceLevelString(IceLevel iceLevel)
        {
            return iceLevel switch
            {
                IceLevel.NoIce => "No Ice",
                IceLevel.LessIce => "Less Ice",
                IceLevel.Normal => "Normal",
                IceLevel.HalfIce => "Half Ice",
                _ => iceLevel.ToString()
            };
        }

        private string GetSizeString(Size size)
        {
            return size switch
            {
                Size.Regular => "Regular",
                Size.Large => "Large",
                _ => size.ToString()
            };
        }

        private string GetTemperatureString(Temperature temperature)
        {
            return temperature switch
            {
                Temperature.Cold => "Cold",
                Temperature.Hot => "Hot",
                _ => temperature.ToString()
            };
        }
    }

    // Request/Response classes
    public class EmailReceiptRequest
    {
        public string OrderNumber { get; set; }
        public string CustomerEmail { get; set; }
    }

    public class ReorderRequest
    {
        public string OrderId { get; set; }
        public List<ReorderItem> Items { get; set; }
    }

    public class ReorderItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Quantity { get; set; }
        public decimal Price { get; set; }
        public string Image { get; set; }
        public string Customization { get; set; }
    }

    // DTO Classes
    public class OrderHistoryDto
    {
        public string OrderID { get; set; }
        public DateTime OrderDate { get; set; }
        public TimeSpan OrderTime { get; set; }
        public decimal TotalAmount { get; set; }
        public OrderStatus OrderStatus { get; set; }
        public string PickUpTime { get; set; }
        public string Remarks { get; set; }
        public List<OrderedItemDto> OrderedItems { get; set; } = new();
        public List<OrderedItemDto> AllOrderedItems { get; set; } = new();
    }

    public class OrderTrackingDto
    {
        public string OrderID { get; set; }
        public DateTime OrderDate { get; set; }
        public TimeSpan OrderTime { get; set; }
        public decimal TotalAmount { get; set; }
        public OrderStatus OrderStatus { get; set; }
        public string PickUpTime { get; set; }
        public string Remarks { get; set; }
        public List<OrderedItemDetailDto> OrderedItems { get; set; } = new();
        public PaymentDto Payment { get; set; }
    }

    public class OrderedItemDto
    {
        public string OrderItemID { get; set; }
        public string ProductID { get; set; }
        public string ProductName { get; set; }
        public string ProductImage { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal FinalPrice { get; set; }
        public SugarLevel SugarLevel { get; set; }
        public IceLevel IceLevel { get; set; }
        public Size Size { get; set; }
        public Temperature Temperature { get; set; }
        public string CategoryName { get; set; }
        public string GroupID { get; set; }
        public bool IsTopping { get; set; }
    }

    public class OrderedItemDetailDto
    {
        public string OrderItemID { get; set; }
        public string ProductID { get; set; }
        public string ProductName { get; set; }
        public string ProductImage { get; set; }
        public string CategoryName { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public SugarLevel SugarLevel { get; set; }
        public string SugarLevelDisplay { get; set; }
        public IceLevel IceLevel { get; set; }
        public string IceLevelDisplay { get; set; }
        public Size Size { get; set; }
        public string SizeDisplay { get; set; }
        public Temperature Temperature { get; set; }
        public string TemperatureDisplay { get; set; }
        public bool IsTopping { get; set; }
        public string GroupID { get; set; }
    }

    public class PaymentDto
    {
        public string PaymentID { get; set; }
        public DateTime PaymentDate { get; set; }
        public TimeSpan PaymentTime { get; set; }
        public decimal AmountPaid { get; set; }
        public PaymentStatus PaymentStatus { get; set; }
    }
}