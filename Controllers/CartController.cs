using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Hubs;
using Mini_Project.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Stripe;
using Stripe.Checkout;
using System.Text;
using IceLevel = Mini_Project.Models.IceLevel;
using Size = Mini_Project.Models.Size;
using SugarLevel = Mini_Project.Models.SugarLevel;
using Temperature = Mini_Project.Models.Temperature;

namespace Mini_Project.Controllers
{
    public class CartController : CustomerAuthController
    {
        private readonly IConfiguration _configuration;
        private readonly DB _context;
        private readonly IHubContext<OrderHub> _hubContext;

        public CartController(IConfiguration configuration, DB context, IHubContext<OrderHub> hubContext)
        {
            _configuration = configuration;
            _context = context;
            _hubContext = hubContext;
        }

        // GET: Cart/Index
        public IActionResult Index()
        {
            return View();
        }

        // GET: Cart/Checkout
        public IActionResult Checkout()
        {
            var userId = HttpContext.Session.GetString("UserId");
            var userName = HttpContext.Session.GetString("UserName");
            var userEmail = HttpContext.Session.GetString("UserEmail");
            ViewBag.StripePublishableKey = _configuration["Stripe:PublishableKey"];

            ViewBag.UserName = userName;
            ViewBag.UserEmail = userEmail;

            return View();
        }

        private decimal RoundCurrency(decimal amount)
        {
            return Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        }

        private (decimal subtotal, decimal tax, decimal total) CalculateOrderTotals(List<CartItemModel> items)
        {
            decimal subtotal = 0;

            // Round each item total
            foreach (var item in items)
            {
                decimal itemTotal = item.Price * item.Quantity;
                subtotal += RoundCurrency(itemTotal);
            }

            subtotal = RoundCurrency(subtotal);
            decimal tax = RoundCurrency(subtotal * 0.06m);
            decimal total = RoundCurrency(subtotal + tax);

            return (subtotal, tax, total);
        }

        // POST: Cart/CreateCheckoutSession
        [HttpPost]
        public IActionResult CreateCheckoutSession([FromBody] CheckoutRequest request)
        {
            try
            {
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "User not logged in" });
                }

                // Generate unique cart ID
                string tempCartId = Guid.NewGuid().ToString("N").Substring(0, 16);
                string cartDataKey = $"cart_{tempCartId}";

                Console.WriteLine($" Creating checkout session with cart ID: {tempCartId}");

                // Round each item total first
                decimal subtotal = 0;
                foreach (var item in request.Items)
                {
                    // Round each item's total to 2 decimal places
                    decimal itemTotal = Math.Round(item.Price * item.Quantity, 2, MidpointRounding.AwayFromZero);
                    subtotal += itemTotal;
                }

                // Round the subtotal again for safety
                subtotal = Math.Round(subtotal, 2, MidpointRounding.AwayFromZero);

                // Calculate tax with rounding
                decimal taxAmount = Math.Round(subtotal * 0.06m, 2, MidpointRounding.AwayFromZero);

                // Calculate total with rounding
                decimal totalWithTax = Math.Round(subtotal + taxAmount, 2, MidpointRounding.AwayFromZero);

                Console.WriteLine($"Rounded Calculations:");
                Console.WriteLine($"Subtotal: {subtotal:F4}");
                Console.WriteLine($"Tax (6%): {taxAmount:F4}");
                Console.WriteLine($"Total: {totalWithTax:F4}");

                // Store cart data
                var settings = new JsonSerializerSettings
                {
                    ReferenceLoopHandling = ReferenceLoopHandling.Ignore
                };

                var cartJson = JsonConvert.SerializeObject(request, settings);

                HttpContext.Session.SetString(cartDataKey, cartJson);
                TempData[cartDataKey] = cartJson;
                TempData.Keep(cartDataKey);

                Console.WriteLine($"Stored cart data (length: {cartJson.Length} chars)");

                StripeConfiguration.ApiKey = _configuration["Stripe:SecretKey"];

                var lineItems = new List<SessionLineItemOptions>();

                // Add each product item
                foreach (var item in request.Items)
                {
                    //  Round the price for Stripe (convert to cents)
                    long unitAmountInCents = (long)(Math.Round(item.Price, 2, MidpointRounding.AwayFromZero) * 100);

                    lineItems.Add(new SessionLineItemOptions
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = "myr",
                            UnitAmount = unitAmountInCents, // Price per unit in cents
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = TruncateString(item.Name, 100)
                            }
                        },
                        Quantity = item.Quantity
                    });

                    Console.WriteLine($"  Item: {item.Name}, Price: {item.Price:F2}, Cents: {unitAmountInCents}");
                }

                // ADD TAX AS SEPARATE LINE ITEM (CORRECTED STRUCTURE)
                if (taxAmount > 0)
                {
                    // Round tax amount for Stripe
                    long taxAmountInCents = (long)(Math.Round(taxAmount, 2, MidpointRounding.AwayFromZero) * 100);

                    lineItems.Add(new SessionLineItemOptions
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = "myr",
                            UnitAmount = taxAmountInCents, // Tax amount in cents
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = "Sales Tax (6%)",
                                Description = "Goods and Services Tax"
                            }
                        },
                        Quantity = 1
                    });

                    Console.WriteLine($"Added tax line item: RM{taxAmount:F2} (Cents: {taxAmountInCents})");
                }

                var userName = HttpContext.Session.GetString("UserName") ?? "Guest";
                var userEmail = HttpContext.Session.GetString("UserEmail") ?? "";

                var metadata = new Dictionary<string, string>
        {
            { "user_id", userId },
            { "user_name", TruncateString(userName, 50) },
            { "cart_id", tempCartId },
            { "item_count", request.Items.Count.ToString() },
            { "subtotal", (subtotal * 100).ToString("F0") },
            { "tax_amount", (taxAmount * 100).ToString("F0") },
            { "total_amount", (totalWithTax * 100).ToString("F0") }
        };

                var options = new SessionCreateOptions
                {
                    PaymentMethodTypes = new List<string> { "card" },
                    LineItems = lineItems,
                    Mode = "payment",
                    SuccessUrl = $"{Request.Scheme}://{Request.Host}/Cart/Success?session_id={{CHECKOUT_SESSION_ID}}&cart_id={tempCartId}",
                    CancelUrl = $"{Request.Scheme}://{Request.Host}/Cart/Checkout",
                    CustomerEmail = userEmail,
                    Metadata = metadata
                };

                var service = new SessionService();
                Session session = service.Create(options);

                Console.WriteLine($"Stripe session created: {session.Id}");
                Console.WriteLine($"Stripe Amount Total: {session.AmountTotal} (our calculation: {totalWithTax * 100})");
                Console.WriteLine($"Match: {session.AmountTotal == totalWithTax * 100}");

                return Json(new
                {
                    success = true,
                    sessionId = session.Id,
                    url = session.Url,
                    calculatedTotal = totalWithTax
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating checkout session: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return Json(new { success = false, message = ex.Message });
            }
        }

        // Helper method to calculate metadata size
        private int CalculateMetadataSize(Dictionary<string, string> metadata)
        {
            int size = 0;
            foreach (var kvp in metadata)
            {
                size += kvp.Key.Length + kvp.Value.Length + 3;
            }
            return size;
        }

        // Helper method to truncate strings safely
        private string TruncateString(string input, int maxLength)
        {
            if (string.IsNullOrEmpty(input)) return "";
            return input.Length <= maxLength ? input : input.Substring(0, maxLength - 3) + "...";
        }

        // GET: Cart/Success
        public async Task<IActionResult> Success(string session_id, string cart_id)
        {
            Console.WriteLine($"========== SUCCESS METHOD CALLED ==========");
            Console.WriteLine($"Session ID: {session_id}");
            Console.WriteLine($"Cart ID: {cart_id}");

            if (string.IsNullOrEmpty(session_id))
            {
                Console.WriteLine("ERROR: Session ID is missing");
                return RedirectToAction("Index", "Home");
            }

            //  START DATABASE TRANSACTION
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                StripeConfiguration.ApiKey = _configuration["Stripe:SecretKey"];
                var service = new SessionService();
                var session = service.Get(session_id);

                Console.WriteLine($"Stripe session retrieved");
                Console.WriteLine($"Payment status: {session.PaymentStatus}");

                if (session.PaymentStatus != "paid")
                {
                    Console.WriteLine($"ERROR: Payment not completed. Status: {session.PaymentStatus}");
                    await transaction.RollbackAsync();
                    TempData["PaymentError"] = "Payment was not successful.";
                    return RedirectToAction("Checkout");
                }

                // Get cart ID
                string cartId = cart_id
                                ?? (session.Metadata.ContainsKey("cart_id") ? session.Metadata["cart_id"] : null)
                                ?? Request.Query["cart_id"].ToString();

                Console.WriteLine($"Cart ID resolved: {cartId}");

                if (string.IsNullOrEmpty(cartId))
                {
                    Console.WriteLine("ERROR: Cart ID not found");
                    await transaction.RollbackAsync();
                    TempData["PaymentError"] = "Cart data not found. Please contact support.";
                    return RedirectToAction("Checkout");
                }

                string cartDataKey = $"cart_{cartId}";

                // Get cart data
                string cartDataJson = HttpContext.Session.GetString(cartDataKey)
                                      ?? TempData[cartDataKey]?.ToString()
                                      ?? TempData.Peek(cartDataKey)?.ToString();

                Console.WriteLine($"Cart data found: {!string.IsNullOrEmpty(cartDataJson)}");

                if (string.IsNullOrEmpty(cartDataJson))
                {
                    Console.WriteLine("ERROR: Cart data expired");
                    await transaction.RollbackAsync();
                    TempData["PaymentError"] = "Cart data expired. Payment successful but order processing failed. Contact support.";
                    return RedirectToAction("Checkout");
                }

                // Deserialize cart data
                var request = JsonConvert.DeserializeObject<CheckoutRequest>(cartDataJson, new JsonSerializerSettings
                {
                    Converters = { new JsonElementConverter() }
                });

                var cartItems = request.Items;
                Console.WriteLine($"Cart items count: {cartItems.Count}");

                //  VALIDATE STOCK AVAILABILITY WITH ROW LOCKS
                Console.WriteLine("LOCKING PRODUCTS AND CHECKING STOCK...");

                var outOfStockItems = new List<string>();

                foreach (var item in cartItems)
                {
                    // Skip toppings for stock check (they're checked with drinks)
                    bool isTopping = await IsToppingProductAsync(item.Id);
                    if (isTopping) continue;

                    // LOCK THE PRODUCT ROW (prevents other transactions from modifying it)
                    var product = await _context.Products
                        .FromSqlRaw("SELECT * FROM Products WITH (UPDLOCK, ROWLOCK) WHERE ProductID = {0}", item.Id)
                        .FirstOrDefaultAsync();

                    if (product == null)
                    {
                        Console.WriteLine($"Product not found: {item.Name}");
                        outOfStockItems.Add($"{item.Name} (Product not found)");
                        continue;
                    }

                    // CHECK STOCK INSIDE TRANSACTION
                    bool isOutOfStock = product.StockQuantity < item.Quantity ||
                                       product.ProductStatus == ProductStatus.OutOfStock;

                    if (isOutOfStock)
                    {
                        Console.WriteLine($"OUT OF STOCK: {product.ProductName} (Available: {product.StockQuantity}, Requested: {item.Quantity})");
                        outOfStockItems.Add($"{product.ProductName} (Requested: {item.Quantity}, Available: {product.StockQuantity})");
                    }
                }

                // IF ANY ITEM IS OUT OF STOCK, ROLLBACK AND REFUND
                if (outOfStockItems.Any())
                {
                    await transaction.RollbackAsync();

                    Console.WriteLine($"ORDER FAILED - OUT OF STOCK ITEMS:");
                    foreach (var item in outOfStockItems)
                    {
                        Console.WriteLine($"   - {item}");
                    }

                    // REFUND THE CUSTOMER VIA STRIPE
                    try
                    {
                        var paymentIntentId = session.PaymentIntentId;
                        if (!string.IsNullOrEmpty(paymentIntentId))
                        {
                            var refundService = new Stripe.RefundService();
                            var refundOptions = new Stripe.RefundCreateOptions
                            {
                                PaymentIntent = paymentIntentId,
                                Reason = Stripe.RefundReasons.RequestedByCustomer
                            };
                            var refund = await refundService.CreateAsync(refundOptions);
                            Console.WriteLine($"REFUND ISSUED: {refund.Id} for RM{refund.Amount / 100.0:F2}");
                        }
                    }
                    catch (Exception refundEx)
                    {
                        Console.WriteLine($"REFUND FAILED: {refundEx.Message}");
                    }

                    // Format error message for modal display
                    var errorMessage = "The following items are no longer available:\\n\\n" +
                        string.Join("\\n", outOfStockItems) +
                        "\\n\\nYour payment has been REFUNDED.\\nPlease adjust your cart and try again.";

                    TempData["StockError"] = errorMessage;
                    TempData["RefundIssued"] = "true";

                    Console.WriteLine("REDIRECTING TO CHECKOUT WITH ERROR");
                    return RedirectToAction("Checkout");
                }

                //  ALL STOCK AVAILABLE PROCEED WITH ORDER CREATION
                Console.WriteLine("ALL ITEMS IN STOCK - CREATING ORDER...");

                string fullRemarks = request.OrderNotes ?? "";
                string fullPickupTime = request.PickupTime ?? "ASAP";

                var customerId = session.Metadata["user_id"];
                Console.WriteLine($"Customer ID: {customerId}");

                // Get or create staff
                var staff = await _context.Staffs
                    .Where(s => s.StaffStatus == StaffStatus.Active)
                    .FirstOrDefaultAsync() ?? await _context.Staffs.FirstOrDefaultAsync();

                string remarks = string.IsNullOrWhiteSpace(fullRemarks) ? "No remarks" : fullRemarks;

                // Generate OrderID
                string orderId = await GetNextOrderIdAsync();
                Console.WriteLine($"Generated Order ID: {orderId}");

                DateTime now = DateTime.Now;
                string formattedTime = now.ToString("HH:mm:ss");
                TimeSpan timeSpan = TimeSpan.Parse(formattedTime);

                // Create order
                var order = new Models.Order
                {
                    OrderID = orderId,
                    CustomerID = customerId,
                    StaffID = staff?.UserID ?? customerId,
                    OrderDate = now.Date,
                    OrderTime = timeSpan,
                    TotalAmount = (decimal)request.Total,
                    OrderStatus = OrderStatus.Pending,
                    Remarks = remarks,
                    PickUpTime = fullPickupTime
                };

                _context.Order.Add(order);
                await _context.SaveChangesAsync();

                Console.WriteLine($"Order saved: {order.OrderID}");

                // Initialize counters
                int orderItemCounter = await GetCurrentMaxOrderItemNumberAsync();
                int groupCounter = await GetCurrentMaxGroupNumberAsync();

                Console.WriteLine($"tarting OrderItemID counter at: {orderItemCounter}");
                Console.WriteLine($"Starting GroupID counter at: {groupCounter}");

                string currentGroupId = null;
                bool isFirstToppingOfDrink = false;

                // PROCESS EACH CART ITEM AND DEDUCT STOCK
                foreach (var item in cartItems)
                {
                    Console.WriteLine($"Processing: {item.Name}");

                    bool isTopping = await IsToppingProductAsync(item.Id);

                    if (!isTopping) // NEW DRINK
                    {
                        groupCounter++;
                        currentGroupId = "GRP" + groupCounter.ToString("D7");
                        Console.WriteLine($"New Group ID for drink '{item.Name}': {currentGroupId}");
                        isFirstToppingOfDrink = true;
                    }
                    else
                    {
                        if (currentGroupId == null)
                        {
                            groupCounter++;
                            currentGroupId = "GRP" + groupCounter.ToString("D7");
                            Console.WriteLine($"Topping '{item.Name}' without drink, created GroupID: {currentGroupId}");
                        }
                        else if (isFirstToppingOfDrink)
                        {
                            Console.WriteLine($"First topping for drink - using Group ID: {currentGroupId}");
                            isFirstToppingOfDrink = false;
                        }
                        else
                        {
                            Console.WriteLine($"Additional topping - using same Group ID: {currentGroupId}");
                        }
                    }

                    //  LOCK PRODUCT ROW AGAIN 
                    var mainProduct = await _context.Products
                        .FromSqlRaw("SELECT * FROM Products WITH (UPDLOCK, ROWLOCK) WHERE ProductID = {0}", item.Id)
                        .Include(p => p.Category)
                        .FirstOrDefaultAsync();

                    if (mainProduct == null)
                    {
                        mainProduct = await _context.Products
                            .Include(p => p.Category)
                            .FirstOrDefaultAsync(p => p.ProductName.Contains(item.Name));
                    }

                    if (mainProduct == null)
                    {
                        Console.WriteLine($"Product not found: {item.Name}");
                        continue;
                    }

                    Console.WriteLine($"Product found: {mainProduct.ProductName} (Stock: {mainProduct.StockQuantity})");

                    // Get customizations
                    var sugarLevel = GetSugarLevelFromItem(item);
                    var iceLevel = GetIceLevelFromItem(item);
                    var size = GetSizeFromItem(item);
                    var temperature = GetTemperatureFromItem(item);

                    // Generate OrderItemID
                    string orderItemId = "ODI" + (++orderItemCounter).ToString("D7");
                    Console.WriteLine($"OrderItemID: {orderItemId}");

                    // Save main product as OrderedItem
                    var orderedItem = new OrderedItem
                    {
                        OrderItemID = orderItemId,
                        OrderID = order.OrderID,
                        ProductID = mainProduct.ProductID,
                        Quantity = item.Quantity,
                        UnitPrice = item.BasePrice > 0 ? item.BasePrice : item.Price,
                        FinalPrice = item.Price * item.Quantity,
                        SugarLevel = sugarLevel,
                        IceLevel = iceLevel,
                        Size = size,
                        Temperature = temperature,
                        GroupID = currentGroupId
                    };

                    _context.OrderedItem.Add(orderedItem);
                    Console.WriteLine($" Added item to order with GroupID: {currentGroupId}");

                    // DEDUCT STOCK 
                    Console.WriteLine($" Deducting stock: {mainProduct.StockQuantity} - {item.Quantity} = {mainProduct.StockQuantity - item.Quantity}");
                    mainProduct.StockQuantity -= item.Quantity;
                    if (mainProduct.StockQuantity < 0) mainProduct.StockQuantity = 0;
                    if (mainProduct.StockQuantity == 0)
                        mainProduct.ProductStatus = ProductStatus.OutOfStock;

                    // Process toppings
                    if (!string.IsNullOrEmpty(item.Customizations) && !isTopping)
                    {
                        try
                        {
                            Console.WriteLine($"Processing toppings for drink...");
                            var customizations = JsonConvert.DeserializeObject<dynamic>(item.Customizations);

                            if (customizations?.toppings != null)
                            {
                                JArray toppingsArray = JArray.FromObject(customizations.toppings);
                                Console.WriteLine($"Found {toppingsArray.Count} toppings");

                                foreach (var toppingObj in toppingsArray)
                                {
                                    var topping = toppingObj.ToObject<ToppingInfo>();
                                    if (topping == null || string.IsNullOrEmpty(topping.id))
                                    {
                                        Console.WriteLine($"Invalid topping");
                                        continue;
                                    }

                                    Console.WriteLine($"Adding topping: {topping.name}");
                                    orderItemCounter = await ProcessToppingAsync(topping, item.Quantity, order.OrderID, currentGroupId,
                                                                          sugarLevel, iceLevel, size, temperature, orderItemCounter);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"  ❌ Error processing toppings: {ex.Message}");
                        }
                    }
                }

                await _context.SaveChangesAsync();
                Console.WriteLine($"All items saved to database");

                // Create payment
                string paymentId = await GetNextPaymentIdAsync();
                var payment = new Payment
                {
                    PaymentID = paymentId,
                    OrderID = order.OrderID,
                    PaymentDate = now.Date,
                    PaymentTime = timeSpan,
                    AmountPaid = order.TotalAmount,
                    PaymentStatus = PaymentStatus.Completed
                };
                _context.Payment.Add(payment);

                await _context.SaveChangesAsync();
                Console.WriteLine($"Payment saved: {paymentId}");

                //  COMMIT TRANSACTION (ALL OR NOTHING!)
                await transaction.CommitAsync();
                Console.WriteLine($"TRANSACTION COMMITTED - ORDER COMPLETE!");

                // BROADCAST STOCK CHANGE VIA SIGNALR
                try
                {
                    await _hubContext.Clients.All.SendAsync(
                        "ReceiveOrderUpdate",
                        order.OrderID,
                        (int)order.OrderStatus,
                        order.OrderStatus.ToString(),
                        order.PickUpTime
                    );
                    Console.WriteLine($"SignalR broadcast sent - Cart pages will refresh stock");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"SignalR broadcast failed: {ex.Message}");
                }

                // Clean up session
                HttpContext.Session.Remove($"cart_{cartId}");
                HttpContext.Session.Remove($"remarks_{cartId}");
                HttpContext.Session.Remove($"pickup_{cartId}");

                TempData.Remove($"cart_{cartId}");
                TempData.Remove($"remarks_{cartId}");
                TempData.Remove($"pickup_{cartId}");
                TempData["ClearCart"] = "true";

                Console.WriteLine($"Cleaned up session and tempdata");

                // Pass data to view
                ViewBag.OrderID = order.OrderID;
                ViewBag.SessionId = session_id;
                ViewBag.CustomerEmail = session.CustomerEmail;
                ViewBag.AmountTotal = order.TotalAmount.ToString("F2");
                ViewBag.PickupTime = order.PickUpTime;
                ViewBag.Remarks = order.Remarks;

                Console.WriteLine($"========== SUCCESS! SHOWING SUCCESS PAGE ==========");

                return View();
            }
            catch (Exception ex)
            {
                // ROLLBACK ON ANY ERROR
                await transaction.RollbackAsync();

                Console.WriteLine($"CRITICAL ERROR in Success method:");
                Console.WriteLine($"Message: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                TempData["PaymentError"] = $"Error processing order: {ex.Message}. Your payment will be refunded.";
                return RedirectToAction("Checkout");
            }
        }


        private async Task<int> GetCurrentMaxGroupNumberAsync()
        {
            try
            {
                var maxId = await _context.OrderedItem
                    .Where(oi => oi.GroupID != null && oi.GroupID.StartsWith("GRP"))
                    .OrderByDescending(oi => oi.GroupID)
                    .Select(oi => oi.GroupID)
                    .FirstOrDefaultAsync();

                if (!string.IsNullOrEmpty(maxId) && maxId.Length > 3)
                {
                    var numberPart = maxId.Substring(3);
                    if (int.TryParse(numberPart, out var current))
                    {
                        return current;
                    }
                }

                return 0;
            }
            catch
            {
                return await _context.OrderedItem.CountAsync();
            }
        }

        public class JsonElementConverter : JsonConverter<System.Text.Json.JsonElement?>
        {
            public override System.Text.Json.JsonElement? ReadJson(
                JsonReader reader,
                Type objectType,
                System.Text.Json.JsonElement? existingValue,
                bool hasExistingValue,
                JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null)
                    return null;

                var token = JToken.Load(reader);
                var json = token.ToString();

                return System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(json);
            }

            public override void WriteJson(
                JsonWriter writer,
                System.Text.Json.JsonElement? value,
                JsonSerializer serializer)
            {
                if (value == null)
                {
                    writer.WriteNull();
                }
                else
                {
                    var json = value.Value.ToString();
                    writer.WriteRawValue(json);
                }
            }
        }

        // Helper method to process a topping
        private async Task<int> ProcessToppingAsync(ToppingInfo topping, int quantity, string orderId, string groupId,
                                               SugarLevel sugarLevel, IceLevel iceLevel,
                                               Models.Size size, Temperature temperature, int orderItemCounter)
        {
            try
            {
                Console.WriteLine($"=== PROCESSING TOPPING: {topping?.name} (ID: {topping?.id}) ===");

                if (topping == null || string.IsNullOrEmpty(topping.id))
                {
                    Console.WriteLine("ERROR: Topping info is null or empty");
                    return orderItemCounter;
                }

                var toppingProduct = await _context.Products
                    .Include(p => p.Category)
                    .FirstOrDefaultAsync(p => p.ProductID == topping.id);

                if (toppingProduct == null)
                {
                    Console.WriteLine($"ERROR: Topping product not found for ID: {topping.id}");
                    return orderItemCounter;
                }

                Console.WriteLine($"Found topping product: {toppingProduct.ProductName}");
                Console.WriteLine($"Category: {toppingProduct.Category?.CategoryName}");

                var categoryName = toppingProduct.Category?.CategoryName ?? "";

                bool isTopping = categoryName.Equals("Toppings", StringComparison.OrdinalIgnoreCase) ||
                                 categoryName.Contains("Toppings", StringComparison.OrdinalIgnoreCase) ||
                                 categoryName.Contains("addon", StringComparison.OrdinalIgnoreCase) ||
                                 categoryName.Contains("extra", StringComparison.OrdinalIgnoreCase);

                if (!isTopping)
                {
                    Console.WriteLine($"SKIPPING: Product {toppingProduct.ProductName} is not classified as topping");
                    return orderItemCounter;
                }

                // Generate OrderItemID using counter (increment AFTER use)
                string toppingOrderItemId = "ODI" + (++orderItemCounter).ToString("D7");
                Console.WriteLine($"Topping OrderItemID: {toppingOrderItemId}");

                var toppingOrderedItem = new OrderedItem
                {
                    OrderItemID = toppingOrderItemId,
                    OrderID = orderId,
                    ProductID = toppingProduct.ProductID,
                    Quantity = quantity,
                    UnitPrice = topping.price,
                    FinalPrice = topping.price * quantity,
                    SugarLevel = sugarLevel,
                    IceLevel = iceLevel,
                    Size = size,
                    Temperature = temperature,
                    GroupID = groupId
                };

                _context.OrderedItem.Add(toppingOrderedItem);

                toppingProduct.StockQuantity -= quantity;
                if (toppingProduct.StockQuantity < 0) toppingProduct.StockQuantity = 0;
                if (toppingProduct.StockQuantity == 0)
                    toppingProduct.ProductStatus = ProductStatus.OutOfStock;

                Console.WriteLine($"SUCCESS: Added topping OrderedItem: {toppingProduct.ProductName} (GroupID={groupId})");

                return orderItemCounter; // Return updated counter
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR processing topping {topping?.name}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return orderItemCounter;
            }
        }

        private async Task<List<Models.Product>> GetToppingProductsAsync()
        {
            return await _context.Products
                .Include(p => p.Category)
                .Where(p => p.Category.CategoryName.Equals("Toppings", StringComparison.OrdinalIgnoreCase) ||
                           p.Category.CategoryName.Contains("Toppings", StringComparison.OrdinalIgnoreCase) ||
                           p.Category.CategoryName.Contains("addon", StringComparison.OrdinalIgnoreCase) ||
                           p.Category.CategoryName.Contains("extra", StringComparison.OrdinalIgnoreCase))
                .ToListAsync();
        }

        private async Task<bool> IsToppingProductAsync(string productId)
        {
            var product = await _context.Products
                .Include(p => p.Category)
                .FirstOrDefaultAsync(p => p.ProductID == productId);

            if (product == null) return false;

            var categoryName = product.Category?.CategoryName ?? "";
            return categoryName.Equals("Toppings", StringComparison.OrdinalIgnoreCase) ||
                   categoryName.Contains("Toppings", StringComparison.OrdinalIgnoreCase) ||
                   categoryName.Contains("addon", StringComparison.OrdinalIgnoreCase) ||
                   categoryName.Contains("extra", StringComparison.OrdinalIgnoreCase);
        }

        // Helper methods for ID generation
        private async Task<string> GetNextOrderIdAsync()
        {
            try
            {
                var maxId = await _context.Order
                    .Where(o => o.OrderID != null && o.OrderID.StartsWith("ORD"))
                    .OrderByDescending(o => o.OrderID)
                    .Select(o => o.OrderID)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;
                if (!string.IsNullOrEmpty(maxId) && maxId.Length > 3)
                {
                    var numberPart = maxId.Substring(3);
                    if (int.TryParse(numberPart, out var current))
                    {
                        nextNumber = current + 1;
                    }
                }

                return "ORD" + nextNumber.ToString("D7");
            }
            catch
            {
                return "ORD" + (await _context.Order.CountAsync() + 1).ToString("D7");
            }
        }

        private async Task<string> GetNextPaymentIdAsync()
        {
            try
            {
                var maxId = await _context.Payment
                    .Where(p => p.PaymentID != null && p.PaymentID.StartsWith("PYM"))
                    .OrderByDescending(p => p.PaymentID)
                    .Select(p => p.PaymentID)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;
                if (!string.IsNullOrEmpty(maxId) && maxId.Length > 3)
                {
                    var numberPart = maxId.Substring(3);
                    if (int.TryParse(numberPart, out var current))
                    {
                        nextNumber = current + 1;
                    }
                }

                return "PYM" + nextNumber.ToString("D7");
            }
            catch
            {
                return "PYM" + (await _context.Payment.CountAsync() + 1).ToString("D7");
            }
        }

        private async Task<string> GetNextGroupIdAsync()
        {
            try
            {
                var maxId = await _context.OrderedItem
                    .Where(oi => oi.GroupID != null && oi.GroupID.StartsWith("GRP"))
                    .OrderByDescending(oi => oi.GroupID)
                    .Select(oi => oi.GroupID)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;
                if (!string.IsNullOrEmpty(maxId) && maxId.Length > 3)
                {
                    var numberPart = maxId.Substring(3);
                    if (int.TryParse(numberPart, out var current))
                    {
                        nextNumber = current + 1;
                    }
                }

                return "GRP" + nextNumber.ToString("D7");
            }
            catch
            {
                return "GRP" + (await _context.OrderedItem.CountAsync() + 1).ToString("D7");
            }
        }

        // Generate OrderItemID
        private async Task<string> GetNextOrderItemIdAsync()
        {
            try
            {
                var maxId = await _context.OrderedItem
                    .Where(oi => oi.OrderItemID != null && oi.OrderItemID.StartsWith("ODI"))
                    .OrderByDescending(oi => oi.OrderItemID)
                    .Select(oi => oi.OrderItemID)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;
                if (!string.IsNullOrEmpty(maxId) && maxId.Length > 3)
                {
                    var numberPart = maxId.Substring(3);
                    if (int.TryParse(numberPart, out var current))
                    {
                        nextNumber = current + 1;
                    }
                }

                return "ODI" + nextNumber.ToString("D7");
            }
            catch
            {
                return "ODI" + (await _context.OrderedItem.CountAsync() + 1).ToString("D7");
            }
        }

        // Get current max OrderItemID number (not the full ID string)
        private async Task<int> GetCurrentMaxOrderItemNumberAsync()
        {
            try
            {
                var maxId = await _context.OrderedItem
                    .Where(oi => oi.OrderItemID != null && oi.OrderItemID.StartsWith("ODI"))
                    .OrderByDescending(oi => oi.OrderItemID)
                    .Select(oi => oi.OrderItemID)
                    .FirstOrDefaultAsync();

                if (!string.IsNullOrEmpty(maxId) && maxId.Length > 3)
                {
                    var numberPart = maxId.Substring(3);
                    if (int.TryParse(numberPart, out var current))
                    {
                        return current;
                    }
                }

                return 0;
            }
            catch
            {
                return await _context.OrderedItem.CountAsync();
            }
        }

        // Helper methods to get customizations from cart item
        private SugarLevel GetSugarLevelFromItem(CartItemModel item)
        {
            try
            {
                if (!string.IsNullOrEmpty(item.Customizations))
                {
                    var customizations = JsonConvert.DeserializeObject<Dictionary<string, object>>(item.Customizations);

                    if (customizations != null && customizations.TryGetValue("sugarLevel", out object sugarLevelObj))
                    {
                        string sugarLevel = sugarLevelObj?.ToString() ?? "100";
                        return sugarLevel switch
                        {
                            "0" => SugarLevel.L0,
                            "30" => SugarLevel.L30,
                            "50" => SugarLevel.L50,
                            "70" => SugarLevel.L70,
                            _ => SugarLevel.L100
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error parsing sugar level: {ex.Message}");
            }

            return SugarLevel.L100;
        }

        private IceLevel GetIceLevelFromItem(CartItemModel item)
        {
            try
            {
                if (!string.IsNullOrEmpty(item.Customizations))
                {
                    var customizations = JsonConvert.DeserializeObject<Dictionary<string, object>>(item.Customizations);

                    if (customizations != null && customizations.TryGetValue("iceLevel", out object iceLevelObj))
                    {
                        string iceLevel = iceLevelObj?.ToString() ?? "Normal";

                        // Better string comparison
                        if (iceLevel.Equals("No Ice", StringComparison.OrdinalIgnoreCase) ||
                            iceLevel.Equals("no-ice", StringComparison.OrdinalIgnoreCase))
                        {
                            return IceLevel.NoIce;
                        }
                        else if (iceLevel.Equals("Less Ice", StringComparison.OrdinalIgnoreCase) ||
                                 iceLevel.Equals("less-ice", StringComparison.OrdinalIgnoreCase))
                        {
                            return IceLevel.LessIce;
                        }
                        else if (iceLevel.Equals("Half Ice", StringComparison.OrdinalIgnoreCase) ||
                                 iceLevel.Equals("half-ice", StringComparison.OrdinalIgnoreCase))
                        {
                            return IceLevel.HalfIce;
                        }
                        else
                        {
                            return IceLevel.Normal;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error parsing ice level: {ex.Message}");
            }

            return IceLevel.Normal;
        }

        private Size GetSizeFromItem(CartItemModel item)
        {
            try
            {
                if (!string.IsNullOrEmpty(item.Customizations))
                {
                    var customizations = JsonConvert.DeserializeObject<Dictionary<string, object>>(item.Customizations);

                    if (customizations != null && customizations.TryGetValue("size", out object sizeObj))
                    {
                        string size = sizeObj?.ToString() ?? "Regular";
                        return size switch
                        {
                            "Large" or "large" or "large-size" => Size.Large,
                            _ => Size.Regular
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error parsing size: {ex.Message}");
            }

            return Size.Regular;
        }

        private Temperature GetTemperatureFromItem(CartItemModel item)
        {
            try
            {
                if (!string.IsNullOrEmpty(item.Customizations))
                {
                    var customizations = JsonConvert.DeserializeObject<Dictionary<string, object>>(item.Customizations);

                    if (customizations != null && customizations.TryGetValue("temperature", out object tempObj))
                    {
                        string temperature = tempObj?.ToString() ?? "Cold";
                        return temperature switch
                        {
                            "Hot" or "hot" => Temperature.Hot,
                            _ => Temperature.Cold
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error parsing temperature: {ex.Message}");
            }

            return Temperature.Cold;
        }
    }

    // Request models
    public class CheckoutRequest
    {
        public List<CartItemModel> Items { get; set; } = new List<CartItemModel>();
        public decimal Total { get; set; }
        public string? PickupTime { get; set; }
        public string? OrderNotes { get; set; }
    }

    public class CartItemModel
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public decimal BasePrice { get; set; }
        public int Quantity { get; set; }
        public string? Image { get; set; }
        public string? Customizations { get; set; }
    }

    public class ToppingInfo
    {
        public string? id { get; set; }
        public string? name { get; set; }
        public decimal price { get; set; }
        public string? image { get; set; }
    }
}