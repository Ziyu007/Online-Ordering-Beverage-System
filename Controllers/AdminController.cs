using Mini_Project.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Mini_Project.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Net.Mail;
using System.Net;
using Mini_Project.ViewModels;

namespace Mini_Project.Controllers
{
    public class AdminController : BaseAuthController
    {
        private readonly DB _context;
        private readonly IConfiguration _configuration;
        private readonly DashboardDataService _dashboardService;
        private readonly EmailService _emailService;

        // Update constructor to include EmailService
        public AdminController(DB context, IConfiguration configuration,
                              DashboardDataService dashboardService,
                              EmailService emailService)
        {
            _context = context;
            _configuration = configuration;
            _dashboardService = dashboardService;
            _emailService = emailService;
            RequiredRole = "Administrator";
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetSalesReport([FromBody] SalesReportRequest request)
        {
            try
            {
                // Validate request
                if (request == null || !ModelState.IsValid)
                {
                    return BadRequest(new { error = "Invalid request data" });
                }

                if (request.FromDate > request.ToDate)
                {
                    return BadRequest(new { error = "From date cannot be later than to date" });
                }

                // Get all data using the service
                var stats = await _dashboardService.GetDashboardStatsAsync(request.FromDate, request.ToDate);
                var dailyRevenue = await _dashboardService.GetDailyRevenueDataAsync(request.FromDate, request.ToDate);
                var categorySales = await _dashboardService.GetCategorySalesDataAsync(request.FromDate, request.ToDate);
                var topProducts = await _dashboardService.GetTopProductsDataAsync(request.FromDate, request.ToDate);
                var timeOfDaySales = await _dashboardService.GetTimeOfDaySalesDataAsync(request.FromDate, request.ToDate);
                var summary = await _dashboardService.GetSummaryStatisticsAsync(request.FromDate, request.ToDate);

                var response = new SalesReportResponse
                {
                    Stats = stats,
                    DailyRevenue = dailyRevenue,
                    CategorySales = categorySales,
                    TopProducts = topProducts,
                    TimeOfDaySales = timeOfDaySales,
                    Summary = summary // This now includes both raw and formatted changes
                };

                return Json(response);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating sales report: {ex.Message}");
                return StatusCode(500, new { error = "An error occurred while generating the report" });
            }
        }

        public async Task<IActionResult> GetInitialDashboardData()
        {
            try
            {
                // Set default date range (last 7 days)
                var toDate = DateTime.UtcNow.Date;
                var fromDate = toDate.AddDays(-6); // Last 7 days including today

                // Get data using the service
                var stats = await _dashboardService.GetDashboardStatsAsync(fromDate, toDate);
                var dailyRevenue = await _dashboardService.GetDailyRevenueDataAsync(fromDate, toDate);
                var categorySales = await _dashboardService.GetCategorySalesDataAsync(fromDate, toDate);
                var topProducts = await _dashboardService.GetTopProductsDataAsync(fromDate, toDate);
                var timeOfDaySales = await _dashboardService.GetTimeOfDaySalesDataAsync(fromDate, toDate);
                var summary = await _dashboardService.GetSummaryStatisticsAsync(fromDate, toDate);

                var response = new SalesReportResponse
                {
                    Stats = stats,
                    DailyRevenue = dailyRevenue,
                    CategorySales = categorySales,
                    TopProducts = topProducts,
                    TimeOfDaySales = timeOfDaySales,
                    Summary = summary // This includes both raw and formatted changes
                };

                return Json(response);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error getting initial dashboard data: {ex.Message}");
                return StatusCode(500, new { error = "An error occurred while loading dashboard data" });
            }
        }

        // NEW: Helper method to calculate percentage change
        private double CalculatePercentageChange(decimal current, decimal previous)
        {
            if (previous == 0)
            {
                // If there's no previous data, show 100% for any positive current value
                return current > 0 ? 100 : 0;
            }

            return (double)((current - previous) / previous * 100);
        }

        // NEW: Helper method to format percentage change
        private string FormatPercentageChange(double percentage)
        {
            if (percentage == 0) return "0%";

            string sign = percentage > 0 ? "+" : "";
            return $"{sign}{Math.Abs(percentage):F1}%";
        }

        // Update the Dashboard action to pass dynamic dates to the view
        public IActionResult Dashboard()
        {
            var userEmail = HttpContext.Session.GetString("UserEmail");
            var admin = _context.Administrators.FirstOrDefault(a => a.Email == userEmail);

            if (admin != null)
            {
                // Ensure Profile has a value
                if (string.IsNullOrEmpty(admin.Profile))
                {
                    admin.Profile = "/images/default-avatar.png";
                    _context.SaveChanges();
                }

                // Set session values correctly
                HttpContext.Session.SetString("UserName", admin.Name);
                HttpContext.Session.SetString("UserEmail", admin.Email);
                HttpContext.Session.SetString("UserAvatar", admin.Profile);
            }

            ViewBag.AdminName = HttpContext.Session.GetString("UserName");
            ViewBag.AdminEmail = HttpContext.Session.GetString("UserEmail");

            // Pass dynamic default dates to the view
            ViewBag.DefaultFromDate = DateTime.Now.AddDays(-7).ToString("yyyy-MM-dd");
            ViewBag.DefaultToDate = DateTime.Now.ToString("yyyy-MM-dd");

            UpdateAdminStats();
            return View();
        }

        // GET: Admin/Profile
        public async Task<IActionResult> Profile()
        {
            var userEmail = HttpContext.Session.GetString("UserEmail");
            if (string.IsNullOrEmpty(userEmail))
            {
                return RedirectToAction("Login", "Account");
            }

            var admin = await _context.Administrators
                .FirstOrDefaultAsync(a => a.Email == userEmail);

            if (admin == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // CRITICAL: Ensure Profile has a value
            if (string.IsNullOrEmpty(admin.Profile))
            {
                admin.Profile = "/images/default-avatar.png";
                await _context.SaveChangesAsync();
            }

            // CRITICAL: Update session with latest profile image from database
            HttpContext.Session.SetString("UserAvatar", admin.Profile);
            HttpContext.Session.SetString("UserName", admin.Name);
            HttpContext.Session.SetString("UserEmail", admin.Email);

            return View(admin);
        }

        // POST: Admin/UpdateProfile
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(string Name, string Email, string Phone)
        {
            var userEmail = HttpContext.Session.GetString("UserEmail");
            if (string.IsNullOrEmpty(userEmail))
            {
                return RedirectToAction("Login", "Account");
            }

            var admin = await _context.Administrators
                .FirstOrDefaultAsync(a => a.Email == userEmail);

            if (admin == null)
            {
                return RedirectToAction("Login", "Account");
            }

            // Check if email is being changed and if it's already taken by another user
            if (admin.Email != Email)
            {
                var emailExists = await _context.Users
                    .AnyAsync(u => u.Email == Email && u.UserID != admin.UserID);

                if (emailExists)
                {
                    TempData["ErrorMessage"] = "Email is already in use by another account";
                    return RedirectToAction("Profile");
                }
            }

            // Update admin details
            admin.Name = Name;
            admin.Email = Email;
            admin.Phone = Phone;

            await _context.SaveChangesAsync();

            // CRITICAL: Update session with new values
            HttpContext.Session.SetString("UserName", admin.Name);
            HttpContext.Session.SetString("UserEmail", admin.Email);
            HttpContext.Session.SetString("UserAvatar", admin.Profile ?? "/images/default-avatar.png");

            TempData["SuccessMessage"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        // Account Management Main Page
        public async Task<IActionResult> AccountManagement(
            string search = "",
            string status = "All",
            string viewType = "card",
            string accountType = "staff",
            string permission = "all",
            int page = 1)
        {
            // Get filtered accounts with pagination
            var model = await GetFilteredAccounts(accountType, search, status, "newest", permission, page, 10);
            model.ViewType = viewType;

            UpdateAdminStats();
            return View(model);
        }

        // GET: Admin/CreateStaff
        public IActionResult CreateStaff()
        {
            var model = new CreateStaffViewModel
            {
                RegistrationDate = DateTime.Now.Date,
                StaffStatus = StaffStatus.Active,
                // Default permissions: order status update and product view
                Permissions = ""
            };

            return View(model);
        }

        // POST: Admin/CreateStaff
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateStaff(CreateStaffViewModel model)
        {
            Console.WriteLine($"=== CREATE STAFF DEBUG ===");
            Console.WriteLine($"ModelState.IsValid: {ModelState.IsValid}");
            Console.WriteLine($"Model Email: {model.Email}");
            Console.WriteLine($"Model Password length: {model.Password?.Length ?? 0}");

            // Clear TempData to prevent old messages from appearing
            TempData.Remove("SuccessMessage");
            TempData.Remove("ErrorMessage");

            if (!ModelState.IsValid)
            {
                Console.WriteLine("Model validation failed:");
                foreach (var key in ModelState.Keys)
                {
                    var errors = ModelState[key].Errors;
                    foreach (var error in errors)
                    {
                        Console.WriteLine($"Validation Error - {key}: {error.ErrorMessage}");
                    }
                }

                // Return the view with the model to show validation errors
                return View(model);
            }

            try
            {
                // Check if email already exists
                var existingUser = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email == model.Email);

                if (existingUser != null)
                {
                    ModelState.AddModelError("Email", "Email is already registered");
                    Console.WriteLine($"Email already exists: {model.Email}");
                    return View(model);
                }

                // Validate password
                if (string.IsNullOrEmpty(model.Password))
                {
                    ModelState.AddModelError("Password", "Password is required");
                    Console.WriteLine("Password is empty");
                    return View(model);
                }

                if (model.Password != model.ConfirmPassword)
                {
                    ModelState.AddModelError("ConfirmPassword", "Passwords do not match");
                    Console.WriteLine("Passwords don't match");
                    return View(model);
                }

                if (model.Password.Length < 6)
                {
                    ModelState.AddModelError("Password", "Password must be at least 6 characters");
                    Console.WriteLine($"Password too short: {model.Password.Length} characters");
                    return View(model);
                }

                // Generate staff ID
                string generatedId = await GenerateNextIdAsync("STF");

                Console.WriteLine($"Generated ID: {generatedId}");

                // Create Staff
                var staff = new Staff
                {
                    UserID = generatedId,
                    Name = model.Name,
                    Email = model.Email,
                    Phone = model.Phone,
                    Password = BCrypt.Net.BCrypt.HashPassword(model.Password),
                    Role = "Staff", // Always "Staff" for staff accounts
                    Profile = "",
                    StaffStatus = model.StaffStatus,
                    Permissions = model.Permissions ?? "", // Set permissions - CRITICAL FOR PERMISSION SYSTEM
                    RegistrationDate = model.RegistrationDate
                };

                _context.Staffs.Add(staff);
                await _context.SaveChangesAsync();

                Console.WriteLine($"Staff created successfully: {generatedId}");

                // ✅ USE THE EMAIL SERVICE HERE WITH DETAILED DEBUGGING
                try
                {
                    Console.WriteLine($"=== ATTEMPTING TO SEND EMAIL ===");
                    Console.WriteLine($"EmailService instance: {_emailService != null}");
                    Console.WriteLine($"To: {model.Email}");
                    Console.WriteLine($"Name: {model.Name}");
                    Console.WriteLine($"UserID: {generatedId}");
                    Console.WriteLine($"Password: {model.Password}");
                    Console.WriteLine($"Role: Staff");

                    // Test configuration before sending
                    var smtpServer = _configuration["EmailSettings:SmtpServer"];
                    var smtpPort = _configuration["EmailSettings:SmtpPort"];
                    var smtpUsername = _configuration["EmailSettings:SmtpUsername"];
                    var smtpPassword = _configuration["EmailSettings:SmtpPassword"];

                    Console.WriteLine($"SMTP Config - Server: {smtpServer}");
                    Console.WriteLine($"SMTP Config - Port: {smtpPort}");
                    Console.WriteLine($"SMTP Config - Username: {smtpUsername}");
                    Console.WriteLine($"SMTP Config - Has Password: {!string.IsNullOrEmpty(smtpPassword)}");

                    await _emailService.SendWelcomeEmail(
                        email: model.Email,
                        name: model.Name,
                        userId: generatedId,
                        password: model.Password,
                        role: "Staff"
                    );
                    Console.WriteLine("✓ Welcome email sent successfully from controller");
                }
                catch (Exception emailEx)
                {
                    Console.WriteLine($"✗ CONTROLLER ERROR: Failed to send welcome email");
                    Console.WriteLine($"✗ Error Message: {emailEx.Message}");
                    Console.WriteLine($"✗ Stack Trace: {emailEx.StackTrace}");
                    if (emailEx.InnerException != null)
                    {
                        Console.WriteLine($"✗ Inner Exception: {emailEx.InnerException.Message}");
                        Console.WriteLine($"✗ Inner Stack Trace: {emailEx.InnerException.StackTrace}");
                    }
                    // Don't fail the whole process if email fails
                }

                TempData["SuccessMessage"] = $"Staff account created successfully! Staff ID: {generatedId}. Welcome email has been sent.";

                // Clear the model to reset the form
                ModelState.Clear();

                // Create a fresh model for the view
                var freshModel = new CreateStaffViewModel
                {
                    RegistrationDate = DateTime.Now.Date,
                    StaffStatus = StaffStatus.Active,
                    Permissions = ""
                };

                // Redirect to Account Management page
                return RedirectToAction("AccountManagement");
            }
            catch (DbUpdateException dbEx)
            {
                Console.WriteLine($"Database error: {dbEx.Message}");
                Console.WriteLine($"Inner exception: {dbEx.InnerException?.Message}");
                TempData["ErrorMessage"] = $"Database error: {dbEx.InnerException?.Message ?? dbEx.Message}";
                return View(model);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"General error: {ex.Message}");
                Console.WriteLine($"StackTrace: {ex.StackTrace}");
                TempData["ErrorMessage"] = $"An error occurred: {ex.Message}";
                return View(model);
            }
        }

        // Helper method to generate next ID with given prefix
        private async Task<string> GenerateNextIdAsync(string prefix)
        {
            try
            {
                // Get the maximum existing ID for this prefix
                var maxId = await _context.Users
                    .Where(u => u.UserID.StartsWith(prefix))
                    .Select(u => u.UserID)
                    .OrderByDescending(id => id)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;

                if (!string.IsNullOrEmpty(maxId) && maxId.Length > prefix.Length)
                {
                    var numberPart = maxId.Substring(prefix.Length);
                    if (int.TryParse(numberPart, out var current))
                    {
                        nextNumber = current + 1;
                    }
                }

                return prefix + nextNumber.ToString("D7"); // Format as STF0000001
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating ID: {ex.Message}");
                // Fallback: use timestamp-based ID
                return prefix + DateTime.Now.ToString("yyyyMMddHHmmss").Substring(2);
            }
        }

        // Check email exists for AJAX validation
        [HttpGet]
        public async Task<JsonResult> CheckEmailExists(string email)
        {
            try
            {
                Console.WriteLine($"=== EMAIL CHECK DEBUG ===");
                Console.WriteLine($"Checking email: {email}");

                if (string.IsNullOrWhiteSpace(email))
                {
                    Console.WriteLine("Email is empty, returning false");
                    return Json(new { exists = false });
                }

                // Normalize email (lowercase, trim)
                email = email.Trim().ToLower();
                Console.WriteLine($"Normalized email: {email}");

                // Check across all user tables (Customers, Staff, Administrators)
                // Use separate queries to avoid any issues
                var existsInCustomers = await _context.Customers
                    .AnyAsync(c => c.Email != null && c.Email.ToLower() == email);

                var existsInStaff = await _context.Staffs
                    .AnyAsync(s => s.Email != null && s.Email.ToLower() == email);

                var existsInAdmins = await _context.Administrators
                    .AnyAsync(a => a.Email != null && a.Email.ToLower() == email);

                bool exists = existsInCustomers || existsInStaff || existsInAdmins;

                Console.WriteLine($"Email check result - Customers: {existsInCustomers}, Staff: {existsInStaff}, Admins: {existsInAdmins}");
                Console.WriteLine($"Final result: Email exists = {exists}");
                Console.WriteLine($"=== END EMAIL CHECK ===");

                return Json(new { exists = exists });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"=== EMAIL CHECK ERROR ===");
                Console.WriteLine($"Error checking email: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                Console.WriteLine($"=== END EMAIL CHECK ERROR ===");
                // Return false on error to not block user
                return Json(new { exists = false, error = ex.Message });
            }
        }

        // Get filtered accounts with pagination
        public async Task<IActionResult> GetAccountsPartial(string accountType, string viewType, string search,
            string status, string sort, string permission = "all", int page = 1, int pageSize = 10)
        {
            var model = await GetFilteredAccounts(accountType, search, status, sort, permission, page, pageSize);
            model.ViewType = viewType;
            model.SelectedAccountType = accountType;

            return PartialView("_AccountManagementPartial", model);
        }

        private async Task<AccountManagementViewModel> GetFilteredAccounts(string accountType, string search,
    string status, string sort, string permission = "all", int page = 1, int pageSize = 10)
        {
            // Get all data
            var staffList = await _context.Staffs.ToListAsync();
            var adminList = await _context.Administrators.ToListAsync();
            var customerList = await _context.Customers.ToListAsync();

            // Create combined account list
            var allAccounts = new List<object>();

            // Add staff
            foreach (var staff in staffList)
            {
                allAccounts.Add(new
                {
                    UserID = staff.UserID,
                    Name = staff.Name,
                    Email = staff.Email,
                    Phone = staff.Phone,
                    Permissions = staff.Permissions,
                    Status = staff.StaffStatus.ToString(),
                    RegistrationDate = staff.RegistrationDate,
                    Profile = staff.Profile,
                    IsActive = staff.StaffStatus == StaffStatus.Active,
                    Role = "Staff"
                });
            }

            // Add administrators
            foreach (var admin in adminList)
            {
                // Check if admin has a corresponding staff record for suspension status
                var staffRecord = staffList.FirstOrDefault(s => s.UserID == admin.UserID);
                bool isActive = true; // Default for admins

                if (staffRecord != null)
                {
                    // Admin has been suspended via staff record
                    isActive = staffRecord.StaffStatus == StaffStatus.Active;
                }

                allAccounts.Add(new
                {
                    UserID = admin.UserID,
                    Name = admin.Name,
                    Email = admin.Email,
                    Phone = admin.Phone,
                    Permissions = "Administrator",
                    Status = isActive ? "Active" : "Inactive",
                    RegistrationDate = admin.RegistrationDate,
                    Profile = admin.Profile,
                    IsActive = isActive,
                    Role = "Administrator"
                });
            }

            // Add customers
            foreach (var customer in customerList)
            {
                // Get customer order statistics
                var orderCount = await _context.Order.CountAsync(o => o.CustomerID == customer.UserID);
                var totalSpent = await _context.Order
                    .Where(o => o.CustomerID == customer.UserID)
                    .SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
                var lastOrderDate = await _context.Order
                    .Where(o => o.CustomerID == customer.UserID)
                    .OrderByDescending(o => o.OrderDate)
                    .Select(o => (DateTime?)o.OrderDate)
                    .FirstOrDefaultAsync();

                allAccounts.Add(new
                {
                    UserID = customer.UserID,
                    Name = customer.Name,
                    Email = customer.Email,
                    Phone = customer.Phone,
                    Permissions = "Customer",
                    Status = "Active",
                    RegistrationDate = customer.RegistrationDate,
                    Profile = customer.Profile,
                    IsActive = true,
                    Role = "Customer",
                    OrderCount = orderCount,
                    TotalSpent = totalSpent,
                    LastOrderDate = lastOrderDate
                });
            }

            // Apply filters
            var filteredAccounts = allAccounts.AsEnumerable();

            // Filter by account type (tab selection)
            if (!string.IsNullOrEmpty(accountType))
            {
                if (accountType.Equals("staff", StringComparison.OrdinalIgnoreCase))
                {
                    // Staff tab shows ONLY Staff (NOT Administrators)
                    filteredAccounts = filteredAccounts.Where(a =>
                    {
                        var acc = a as dynamic;
                        string permissions = acc.Permissions as string;
                        return permissions != "Customer" && permissions != "Administrator";
                    });
                }
                else if (accountType.Equals("customer", StringComparison.OrdinalIgnoreCase))
                {
                    // Customer tab shows only Customer
                    filteredAccounts = filteredAccounts.Where(a =>
                    {
                        var acc = a as dynamic;
                        return (acc.Permissions as string) == "Customer";
                    });
                }
            }

            // Filter by search
            if (!string.IsNullOrEmpty(search))
            {
                filteredAccounts = filteredAccounts.Where(a =>
                {
                    var acc = a as dynamic;
                    return (acc.Name as string)?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
                           (acc.Email as string)?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
                           (acc.UserID as string)?.Contains(search, StringComparison.OrdinalIgnoreCase) == true ||
                           (acc.Phone as string)?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
                });
            }

            // Filter by status
            if (!string.IsNullOrEmpty(status) && status != "All" && accountType == "staff")
            {
                filteredAccounts = filteredAccounts.Where(a =>
                {
                    var acc = a as dynamic;
                    string statusValue = acc.Status as string;
                    return statusValue?.Equals(status, StringComparison.OrdinalIgnoreCase) == true;
                });
            }

            // Filter by permission (NEW)
            if (!string.IsNullOrEmpty(permission) && permission != "all" && accountType == "staff")
            {
                filteredAccounts = filteredAccounts.Where(a =>
                {
                    var acc = a as dynamic;
                    string permissions = acc.Permissions as string;
                    string role = acc.Role as string;

                    if (role == "Administrator")
                    {
                        return permission == "Administrator";
                    }

                    if (string.IsNullOrEmpty(permissions))
                    {
                        return permission == "Default";
                    }

                    // Check if permissions contain the selected filter
                    var permList = permissions?.Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => p.Trim())
                        .ToList() ?? new List<string>();

                    if (permission == "ProductManagement" && permList.Contains("ProductManagement"))
                        return true;
                    if (permission == "InventoryManagement" && permList.Contains("InventoryManagement"))
                        return true;
                    if (permission == "Both" && permList.Contains("ProductManagement") && permList.Contains("InventoryManagement"))
                        return true;
                    if (permission == "Default" && string.IsNullOrEmpty(permissions))
                        return true;

                    return false;
                });
            }

            // Apply sorting
            switch (sort?.ToLower())
            {
                case "oldest":
                    filteredAccounts = filteredAccounts.OrderBy(a => ((dynamic)a).RegistrationDate);
                    break;
                case "name":
                    filteredAccounts = filteredAccounts.OrderBy(a => ((dynamic)a).Name);
                    break;
                case "orders":
                    // Only for customers
                    if (accountType == "customer")
                    {
                        filteredAccounts = filteredAccounts.OrderByDescending(a => ((dynamic)a).OrderCount);
                    }
                    else
                    {
                        filteredAccounts = filteredAccounts.OrderByDescending(a => ((dynamic)a).RegistrationDate);
                    }
                    break;
                case "spent":
                    // Only for customers
                    if (accountType == "customer")
                    {
                        filteredAccounts = filteredAccounts.OrderByDescending(a => ((dynamic)a).TotalSpent);
                    }
                    else
                    {
                        filteredAccounts = filteredAccounts.OrderByDescending(a => ((dynamic)a).RegistrationDate);
                    }
                    break;
                case "newest":
                default:
                    filteredAccounts = filteredAccounts.OrderByDescending(a => ((dynamic)a).RegistrationDate);
                    break;
            }

            var resultList = filteredAccounts.ToList();
            var totalCount = resultList.Count;

            // Apply pagination
            var paginatedAccounts = resultList
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            // ========== CRITICAL FIX: Get total counts directly from database ==========
            var totalStaffCount = await _context.Staffs.CountAsync();
            var activeStaffCount = await _context.Staffs.CountAsync(s => s.StaffStatus == StaffStatus.Active);
            var inactiveStaffCount = totalStaffCount - activeStaffCount;
            var totalCustomerCount = await _context.Customers.CountAsync();

            return new AccountManagementViewModel
            {
                Accounts = paginatedAccounts,
                Search = search,
                SelectedStatus = status,
                SelectedPermission = permission,
                ViewType = "card",
                SelectedAccountType = accountType,
                Statuses = new List<string> { "All", "Active", "Inactive" },
                Permissions = new List<string> { "all", "Administrator", "Default", "ProductManagement", "InventoryManagement", "Both" },
                AccountTypes = new List<string> { "staff", "customer" },
                TotalCount = totalCount,
                CurrentPage = page,
                PageSize = pageSize,
                TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize),

                // ========== ADD THESE PROPERTIES ==========
                TotalStaffCount = totalStaffCount,
                ActiveStaffCount = activeStaffCount,
                InactiveStaffCount = inactiveStaffCount,
                TotalCustomerCount = totalCustomerCount
            };
        }

        // Edit Staff Account - GET
        public async Task<IActionResult> EditStaff(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                TempData["ErrorMessage"] = "Staff ID is required!";
                return RedirectToAction("AccountManagement");
            }

            // Get staff
            var staff = await _context.Staffs.FirstOrDefaultAsync(s => s.UserID == id);

            if (staff == null)
            {
                TempData["ErrorMessage"] = "Staff not found!";
                return RedirectToAction("AccountManagement");
            }

            // Format phone number for display (ensure it's in local format)
            if (!string.IsNullOrEmpty(staff.Phone))
            {
                // Remove any non-digit characters and ensure it starts with 0
                var digits = System.Text.RegularExpressions.Regex.Replace(staff.Phone, @"\D", "");

                if (digits.StartsWith("60"))
                {
                    // Convert from +60 format to local
                    digits = "0" + digits.Substring(2);
                }
                else if (!digits.StartsWith("0"))
                {
                    // Ensure it starts with 0
                    digits = "0" + digits;
                }

                staff.Phone = digits;
            }

            // Set permissions dropdown value
            ViewBag.PermissionsValue = staff.Permissions ?? "";

            return View(staff);
        }

        // Customer Details - GET
        public async Task<IActionResult> CustomerDetails(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                TempData["ErrorMessage"] = "Customer ID is required!";
                return RedirectToAction("AccountManagement");
            }

            var customer = await _context.Customers
                .Include(c => c.Orders)
                    .ThenInclude(o => o.OrderedItems)
                        .ThenInclude(oi => oi.Product)
                .Include(c => c.Orders)
                    .ThenInclude(o => o.Payments)
                .FirstOrDefaultAsync(c => c.UserID == id);

            if (customer == null)
            {
                TempData["ErrorMessage"] = "Customer not found!";
                return RedirectToAction("AccountManagement");
            }

            // Calculate customer statistics
            var totalOrders = customer.Orders?.Count ?? 0;
            var totalSpent = customer.Orders?.Sum(o => o.TotalAmount) ?? 0;
            var lastOrderDate = customer.Orders?.OrderByDescending(o => o.OrderDate).FirstOrDefault()?.OrderDate;
            var favoriteCategory = await GetFavoriteCategory(id);

            ViewBag.TotalOrders = totalOrders;
            ViewBag.TotalSpent = totalSpent;
            ViewBag.LastOrderDate = lastOrderDate;
            ViewBag.FavoriteCategory = favoriteCategory;

            return View(customer);
        }

        // Helper method to get customer's favorite category
        private async Task<string> GetFavoriteCategory(string customerId)
        {
            var favoriteCategory = await _context.OrderedItem
                .Where(oi => _context.Order
                    .Where(o => o.CustomerID == customerId)
                    .Select(o => o.OrderID)
                    .Contains(oi.OrderID))
                .GroupBy(oi => oi.Product.CategoryID)
                .Select(g => new
                {
                    CategoryId = g.Key,
                    Count = g.Count()
                })
                .OrderByDescending(g => g.Count)
                .FirstOrDefaultAsync();

            if (favoriteCategory != null)
            {
                var category = await _context.Category
                    .FirstOrDefaultAsync(c => c.CategoryID == favoriteCategory.CategoryId);
                return category?.CategoryName ?? "Unknown";
            }

            return "No orders yet";
        }

        // Edit Staff Account - POST
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditStaff(Staff model)
        {
            // Get staff first to ensure it exists
            var staff = await _context.Staffs.FirstOrDefaultAsync(s => s.UserID == model.UserID);

            if (staff == null)
            {
                TempData["ErrorMessage"] = "Staff not found!";
                return RedirectToAction("AccountManagement");
            }

            // Check if email is being changed and if it's already taken
            string currentEmail = staff.Email;
            if (currentEmail != model.Email)
            {
                var existingUser = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email == model.Email && u.UserID != model.UserID);
                if (existingUser != null)
                {
                    ModelState.AddModelError("Email", "Email address is already registered to another user.");
                    return View(model);
                }
            }

            // Debug logging
            Console.WriteLine($"=== EDIT STAFF DEBUG ===");
            Console.WriteLine($"Model Phone: {model.Phone}");
            Console.WriteLine($"Form Phone: {Request.Form["Phone"]}");

            // Get phone from form
            var phoneInput = Request.Form["Phone"].ToString();
            Console.WriteLine($"Phone input: {phoneInput}");

            // Extract digits only for storage
            var digitsOnly = System.Text.RegularExpressions.Regex.Replace(phoneInput, @"\D", "");
            Console.WriteLine($"Digits only: {digitsOnly}");

            // Validate Malaysian phone number format
            if (!digitsOnly.StartsWith("0"))
            {
                ModelState.AddModelError("Phone", "Please enter a valid Malaysian phone number starting with 0");
                return View(model);
            }

            if (digitsOnly.Length != 10 && digitsOnly.Length != 11)
            {
                ModelState.AddModelError("Phone", "Malaysian phone number must be 10 or 11 digits");
                return View(model);
            }

            // Update staff with manual model binding
            staff.Name = model.Name;
            staff.Email = model.Email;
            staff.Phone = digitsOnly; // Store only digits
            staff.Permissions = model.Permissions ?? ""; // Update permissions

            // Handle StaffStatus - use TryParse to convert string to enum
            if (Enum.TryParse<StaffStatus>(Request.Form["StaffStatus"].ToString(), out var staffStatus))
            {
                staff.StaffStatus = staffStatus;
            }
            else
            {
                // Default to Active if parsing fails
                staff.StaffStatus = StaffStatus.Active;
            }

            Console.WriteLine($"Updated staff: {staff.Name}, Phone: {staff.Phone}, Permissions: {staff.Permissions}");
            Console.WriteLine($"=== END EDIT STAFF DEBUG ===");

            try
            {
                _context.Staffs.Update(staff);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Staff account for {model.Name} updated successfully!";
                UpdateAdminStats();
                return RedirectToAction("AccountManagement");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating staff: {ex.Message}");
                ModelState.AddModelError("", $"An error occurred: {ex.Message}");
                return View(model);
            }
        }

        // Toggle Staff Status
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleStaffStatus(string id)
        {
            try
            {
                if (string.IsNullOrEmpty(id))
                {
                    return Json(new { success = false, message = "User ID is required!" });
                }

                // Check if it's Staff
                var staff = await _context.Staffs.FirstOrDefaultAsync(s => s.UserID == id);
                if (staff != null)
                {
                    // Toggle staff status
                    staff.StaffStatus = staff.StaffStatus == StaffStatus.Active ? StaffStatus.Inactive : StaffStatus.Active;

                    _context.Staffs.Update(staff);
                    await _context.SaveChangesAsync();

                    var action = staff.StaffStatus == StaffStatus.Active ? "activated" : "suspended";
                    UpdateAdminStats();

                    return Json(new
                    {
                        success = true,
                        message = $"{staff.Name} has been {action} successfully!",
                        newStatus = staff.StaffStatus.ToString(),
                        newStatusBadge = staff.StaffStatus == StaffStatus.Active ? "active" : "inactive"
                    });
                }

                // Check if it's Administrator
                var admin = await _context.Administrators.FirstOrDefaultAsync(a => a.UserID == id);
                if (admin != null)
                {
                    // For administrators, we need to check/create staff record for suspension
                    var existingStaff = await _context.Staffs.FirstOrDefaultAsync(s => s.UserID == id);

                    bool isCurrentlyActive = true;
                    StaffStatus newStatus = StaffStatus.Active;

                    if (existingStaff != null)
                    {
                        // Admin has existing staff record for suspension tracking
                        isCurrentlyActive = existingStaff.StaffStatus == StaffStatus.Active;
                        newStatus = isCurrentlyActive ? StaffStatus.Inactive : StaffStatus.Active;
                        existingStaff.StaffStatus = newStatus;
                        _context.Staffs.Update(existingStaff);
                    }
                    else
                    {
                        // Create new staff record for suspension tracking
                        newStatus = StaffStatus.Inactive; // Start as suspended
                        var newStaff = new Staff
                        {
                            UserID = admin.UserID,
                            Name = admin.Name,
                            Email = admin.Email,
                            Phone = admin.Phone,
                            Password = admin.Password,
                            Role = "Staff",
                            Profile = admin.Profile,
                            StaffStatus = newStatus,
                            Permissions = "", // Admin suspension doesn't affect permissions
                            RegistrationDate = admin.RegistrationDate
                        };
                        _context.Staffs.Add(newStaff);
                    }

                    await _context.SaveChangesAsync();
                    UpdateAdminStats();

                    var action = newStatus == StaffStatus.Active ? "activated" : "suspended";
                    return Json(new
                    {
                        success = true,
                        message = $"{admin.Name} has been {action} successfully!",
                        newStatus = newStatus.ToString(),
                        newStatusBadge = newStatus == StaffStatus.Active ? "active" : "inactive"
                    });
                }

                return Json(new { success = false, message = "User not found!" });
            }
            catch (DbUpdateException dbEx)
            {
                Console.WriteLine($"Database error while toggling status: {dbEx.Message}");
                Console.WriteLine($"Inner exception: {dbEx.InnerException?.Message}");
                return Json(new
                {
                    success = false,
                    message = "Database error occurred while updating status."
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"General error while toggling status: {ex.Message}");
                Console.WriteLine($"StackTrace: {ex.StackTrace}");
                return Json(new
                {
                    success = false,
                    message = "An unexpected error occurred. Please try again."
                });
            }
        }

        // NEW: Get Customer Orders Statistics
        [HttpGet]
        public async Task<IActionResult> GetCustomerStats(string customerId)
        {
            try
            {
                var orders = await _context.Order
                    .Where(o => o.CustomerID == customerId)
                    .ToListAsync();

                var monthlyStats = orders
                    .GroupBy(o => new { o.OrderDate.Year, o.OrderDate.Month })
                    .Select(g => new
                    {
                        Month = new DateTime(g.Key.Year, g.Key.Month, 1).ToString("MMM yyyy"),
                        OrderCount = g.Count(),
                        TotalSpent = g.Sum(o => o.TotalAmount)
                    })
                    .OrderBy(g => g.Month)
                    .ToList();

                var topProducts = await _context.OrderedItem
                    .Where(oi => _context.Order
                        .Where(o => o.CustomerID == customerId)
                        .Select(o => o.OrderID)
                        .Contains(oi.OrderID))
                    .GroupBy(oi => oi.ProductID)
                    .Select(g => new
                    {
                        ProductId = g.Key,
                        ProductName = g.First().Product.ProductName,
                        Quantity = g.Sum(oi => oi.Quantity)
                    })
                    .OrderByDescending(g => g.Quantity)
                    .Take(5)
                    .ToListAsync();

                return Json(new
                {
                    success = true,
                    totalOrders = orders.Count,
                    totalSpent = orders.Sum(o => o.TotalAmount),
                    averageOrderValue = orders.Any() ? orders.Average(o => o.TotalAmount) : 0,
                    monthlyStats,
                    topProducts
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"Error: {ex.Message}" });
            }
        }

        // NEW: Reset Customer Password
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetCustomerPassword(string customerId)
        {
            try
            {
                var customer = await _context.Customers.FirstOrDefaultAsync(c => c.UserID == customerId);
                if (customer == null)
                {
                    return Json(new { success = false, message = "Customer not found!" });
                }

                // Generate a temporary password
                var tempPassword = GenerateTemporaryPassword();
                customer.Password = BCrypt.Net.BCrypt.HashPassword(tempPassword);

                _context.Customers.Update(customer);
                await _context.SaveChangesAsync();

                // Send password reset email
                await SendPasswordResetEmail(customer.Email, customer.Name, tempPassword);

                return Json(new
                {
                    success = true,
                    message = $"Password reset successful. Temporary password: {tempPassword}",
                    tempPassword = tempPassword // For display only
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"Error: {ex.Message}" });
            }
        }

        private string GenerateTemporaryPassword()
        {
            const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!@#$%^&*";
            var random = new Random();
            return new string(Enumerable.Repeat(chars, 10)
                .Select(s => s[random.Next(s.Length)]).ToArray());
        }

        private async Task SendPasswordResetEmail(string email, string name, string tempPassword)
        {
            try
            {
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var smtpPort = int.Parse(_configuration["EmailSettings:SmtpPort"]);
                var smtpUsername = _configuration["EmailSettings:SmtpUsername"];
                var smtpPassword = _configuration["EmailSettings:SmtpPassword"];
                var fromEmail = _configuration["EmailSettings:FromEmail"];
                var fromName = _configuration["EmailSettings:FromName"];

                using (var client = new SmtpClient(smtpServer, smtpPort))
                {
                    client.UseDefaultCredentials = false;
                    client.Credentials = new NetworkCredential(smtpUsername, smtpPassword);
                    client.EnableSsl = true;

                    var mailMessage = new MailMessage
                    {
                        From = new MailAddress(fromEmail, fromName),
                        Subject = $"Mystery Leaf - Password Reset",
                        Body = $@"
Dear {name},

Your password has been reset by the system administrator.

Here is your temporary password: {tempPassword}

IMPORTANT:
1. Please login immediately and change your password
2. This temporary password is valid for 24 hours
3. For security reasons, do not share this password

Login URL: https://yourdomain.com/Account/Login

If you did not request a password reset, please contact our support team immediately.

Best regards,
Mystery Leaf Support Team

-------------------------
This is an automated message. Please do not reply.
                        ",
                        IsBodyHtml = false
                    };

                    mailMessage.To.Add(email);
                    await client.SendMailAsync(mailMessage);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error sending password reset email: {ex.Message}");
            }
        }

        private void UpdateAdminStats()
        {
            try
            {
                var activeStaffCount = _context.Staffs.Count(s => s.StaffStatus == StaffStatus.Active);
                var totalStaffCount = _context.Staffs.Count();
                var totalAdminsCount = _context.Administrators.Count();
                var totalCustomersCount = _context.Customers.Count();

                // Use UtcNow for consistency
                var today = DateTime.UtcNow.Date;
                var todayOrders = _context.Order.Count(o => o.OrderDate.Date == today);
                var pendingOrders = _context.Order.Count(o => o.OrderStatus == OrderStatus.Pending);

                // Calculate total revenue for today
                var revenueToday = _context.Payment
                    .Where(p => p.PaymentDate.Date == today && p.PaymentStatus == PaymentStatus.Completed)
                    .Sum(p => (decimal?)p.AmountPaid) ?? 0;

                HttpContext.Session.SetInt32("ActiveStaff", activeStaffCount);
                HttpContext.Session.SetInt32("TotalStaff", totalStaffCount + totalAdminsCount);
                HttpContext.Session.SetInt32("TotalCustomers", totalCustomersCount);
                HttpContext.Session.SetInt32("TodayOrders", todayOrders);
                HttpContext.Session.SetInt32("PendingOrders", pendingOrders);
                HttpContext.Session.SetString("RevenueToday", revenueToday.ToString("F2"));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating admin stats: {ex.Message}");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GetYesterdayData([FromBody] DateRequest request)
        {
            try
            {
                // Validate request
                if (request == null || !ModelState.IsValid)
                {
                    return BadRequest(new { error = "Invalid request data" });
                }

                // Get data for the specified date (yesterday)
                var targetDate = request.Date.Date;

                // 1. Calculate yesterday's revenue (total of completed payments)
                var yesterdayRevenue = await _context.Payment
                    .Where(p => p.PaymentDate.Date == targetDate &&
                               p.PaymentStatus == PaymentStatus.Completed)
                    .SumAsync(p => (decimal?)p.AmountPaid) ?? 0;

                // 2. Calculate yesterday's order count
                var yesterdayOrders = await _context.Order
                    .CountAsync(o => o.OrderDate.Date == targetDate);

                // 3. Calculate yesterday's NEW CUSTOMERS (customers who registered yesterday)
                var yesterdayNewCustomers = await _context.Customers
                    .CountAsync(c => c.RegistrationDate.Date == targetDate); // CHANGED: This is NEW customers

                return Json(new
                {
                    revenue = yesterdayRevenue,
                    orders = yesterdayOrders,
                    customers = yesterdayNewCustomers // CHANGED: This is now NEW customers, not total
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error getting yesterday data: {ex.Message}");
                return StatusCode(500, new { error = "An error occurred while fetching yesterday's data" });
            }
        }

        public class DateRequest
        {
            public DateTime Date { get; set; }
        }
    }
}