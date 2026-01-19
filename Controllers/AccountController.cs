using BCrypt.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Mini_Project.Models;
using System.Net;
using System.Net.Mail;

namespace Mini_Project.Controllers
{
    public class AccountController : Controller
    {
        private readonly DB _context;
        private readonly IConfiguration _configuration;

        // Store OTPs temporarily (use cache/database in production)
        private static Dictionary<string, (string otp, DateTime expiry)> otpStore = new Dictionary<string, (string, DateTime)>();

        public AccountController(DB context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // Helper method to restore session from cookies
        private async Task<bool> RestoreSessionFromCookies()
        {
            // Check if cookies exist and session is empty
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("UserId")))
            {
                var userId = Request.Cookies["UserId"];
                if (!string.IsNullOrEmpty(userId))
                {
                    var userRole = Request.Cookies["UserRole"];
                    if (userRole == "Staff")
                    {
                        var staff = await _context.Staffs
                            .FirstOrDefaultAsync(s => s.UserID == userId);

                        if (staff != null && staff.StaffStatus == StaffStatus.Inactive)
                        {
                            // Clear cookies for inactive staff
                            Response.Cookies.Delete("UserId");
                            Response.Cookies.Delete("UserName");
                            Response.Cookies.Delete("UserRole");
                            Response.Cookies.Delete("UserEmail");
                            Response.Cookies.Delete("UserPermissions");
                            Response.Cookies.Delete("ProfilePicture");
                            return false;
                        }
                    }

                    // Restore session from cookies
                    HttpContext.Session.SetString("UserId", userId);
                    HttpContext.Session.SetString("UserName", Request.Cookies["UserName"] ?? "");
                    HttpContext.Session.SetString("UserRole", Request.Cookies["UserRole"] ?? "");
                    HttpContext.Session.SetString("UserEmail", Request.Cookies["UserEmail"] ?? "");
                    // ADDED: Restore permissions from cookies
                    HttpContext.Session.SetString("UserPermissions", Request.Cookies["UserPermissions"] ?? "");

                    var profilePic = Request.Cookies["ProfilePicture"];
                    if (!string.IsNullOrEmpty(profilePic))
                    {
                        HttpContext.Session.SetString("ProfilePicture", profilePic);
                    }
                    return true;
                }
            }
            return false;
        }


        // GET: Account/Login
        public async Task<IActionResult> Login(string? returnUrl)
        {
            // Restore session from cookies if Remember Me was checked
            await RestoreSessionFromCookies();

            // If user is already logged in, redirect them
            var userId = HttpContext.Session.GetString("UserId");
            if (!string.IsNullOrEmpty(userId))
            {
                var userRole = HttpContext.Session.GetString("UserRole");
                return userRole switch
                {
                    "Administrator" => RedirectToAction("Dashboard", "Admin"),
                    "Staff" => RedirectToAction("Dashboard", "Staff"),
                    _ => RedirectToAction("Index", "Home")
                };
            }

            ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        // POST: Account/Login
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? RecaptchaResponse, string? returnUrl)
        {
            // Verify reCAPTCHA
            if (string.IsNullOrEmpty(RecaptchaResponse))
            {
                ModelState.AddModelError("", "Please complete the reCAPTCHA verification");
                ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
                return View(model);
            }

            // Validate reCAPTCHA with Google
            var isRecaptchaValid = await ValidateRecaptcha(RecaptchaResponse);
            if (!isRecaptchaValid)
            {
                ModelState.AddModelError("", "reCAPTCHA validation failed. Please try again");
                ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
                return View(model);
            }

            if (ModelState.IsValid)
            {
                // Find user by email or phone
                var user = await _context.Users
                    .FirstOrDefaultAsync(u => u.Name == model.UsernameOrEmail || u.Email == model.UsernameOrEmail || u.Phone == model.UsernameOrEmail);

                if (user != null && BCrypt.Net.BCrypt.Verify(model.Password, user.Password))
                {
                    // CHECK IF STAFF IS INACTIVE
                    if (user.Role == "Staff")
                    {
                        var staff = await _context.Staffs
                            .FirstOrDefaultAsync(s => s.UserID == user.UserID);

                        if (staff != null)
                        {
                            // Check if staff is inactive (disabled)
                            if (staff.StaffStatus == StaffStatus.Inactive)
                            {
                                ModelState.AddModelError("", "Your account has been disabled. Please contact administrator.");
                                ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
                                return View(model);
                            }
                        }

                        // Also check if staff record exists
                        if (staff == null)
                        {
                            ModelState.AddModelError("", "Staff record not found. Please contact administrator.");
                            ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
                            return View(model);
                        }
                    }

                    // Get user permissions based on role
                    string permissions = "";

                    if (user.Role == "Staff")
                    {
                        // For Staff, get permissions from Staff table
                        var staff = await _context.Staffs
                            .FirstOrDefaultAsync(s => s.UserID == user.UserID);
                        permissions = staff?.Permissions ?? "";
                    }
                    else if (user.Role == "Administrator")
                    {
                        // For Administrator, set as "Administrator" permission
                        permissions = "Administrator";
                    }
                    // For Customer, permissions remain empty

                    // Store user info in session
                    HttpContext.Session.SetString("UserId", user.UserID);
                    HttpContext.Session.SetString("UserName", user.Name);
                    HttpContext.Session.SetString("UserRole", user.Role);
                    HttpContext.Session.SetString("UserEmail", user.Email);
                    // CRITICAL: Store permissions in session
                    HttpContext.Session.SetString("UserPermissions", permissions);

                    // Store profile picture if exists
                    if (!string.IsNullOrEmpty(user.Profile))
                    {
                        HttpContext.Session.SetString("ProfilePicture", user.Profile);
                    }

                    // Handle Remember Me with Cookies
                    if (model.RememberMe)
                    {
                        // Create persistent cookies that last 30 days
                        var cookieOptions = new CookieOptions
                        {
                            Expires = DateTimeOffset.Now.AddDays(30),
                            HttpOnly = true,
                            Secure = false, // Set to true if using HTTPS
                            SameSite = SameSiteMode.Lax
                        };

                        Response.Cookies.Append("UserId", user.UserID, cookieOptions);
                        Response.Cookies.Append("UserName", user.Name, cookieOptions);
                        Response.Cookies.Append("UserRole", user.Role, cookieOptions);
                        Response.Cookies.Append("UserEmail", user.Email, cookieOptions);
                        // CRITICAL: Store permissions in cookies too
                        Response.Cookies.Append("UserPermissions", permissions, cookieOptions);

                        if (!string.IsNullOrEmpty(user.Profile))
                        {
                            Response.Cookies.Append("ProfilePicture", user.Profile, cookieOptions);
                        }
                    }
                    else
                    {
                        // Remove cookies if Remember Me is unchecked
                        Response.Cookies.Delete("UserId");
                        Response.Cookies.Delete("UserName");
                        Response.Cookies.Delete("UserRole");
                        Response.Cookies.Delete("UserEmail");
                        Response.Cookies.Delete("UserPermissions"); // ADDED: Clear permissions cookie
                        Response.Cookies.Delete("ProfilePicture");
                    }
                    // Check if there's a pending cart item from before login
                    TempData["CheckPendingCart"] = "true";

                    // Redirect based on role
                    if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    {
                        return Redirect(returnUrl);
                    }

                    // Role-based redirection
                    return user.Role switch
                    {
                        "Administrator" => RedirectToAction("Dashboard", "Admin"),
                        "Staff" => RedirectToAction("Dashboard", "Staff"),
                        _ => RedirectToAction("Index", "Home") // Customer or default
                    };
                }
                else
                {
                    ModelState.AddModelError("", "Invalid email/phone or password");
                }
            }
            ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
            return View(model);
        }

        // GET: Check if user is logged in 
        [HttpGet]
        public IActionResult CheckLoginStatus()
        {
            var userId = HttpContext.Session.GetString("UserId");
            return Json(new { isLoggedIn = !string.IsNullOrEmpty(userId) });
        }

        // Helper method to validate reCAPTCHA
        private async Task<bool> ValidateRecaptcha(string recaptchaResponse)
        {
            try
            {
                // ADD DEBUGGING
                Console.WriteLine($"=== RECAPTCHA DEBUG ===");
                Console.WriteLine($"Response Token: {recaptchaResponse}");

                var secretKey = _configuration["Recaptcha:SecretKey"];
                Console.WriteLine($"Secret Key (first 15 chars): {secretKey?.Substring(0, Math.Min(15, secretKey?.Length ?? 0))}...");

                var apiUrl = $"https://www.google.com/recaptcha/api/siteverify?secret={secretKey}&response={recaptchaResponse}";

                using (var httpClient = new HttpClient())
                {
                    var response = await httpClient.PostAsync(apiUrl, null);
                    var jsonString = await response.Content.ReadAsStringAsync();

                    // ADD THIS - Show Google's response
                    Console.WriteLine($"Google API Response: {jsonString}");

                    var result = System.Text.Json.JsonDocument.Parse(jsonString);
                    var success = result.RootElement.GetProperty("success").GetBoolean();

                    Console.WriteLine($"Validation Result: {success}");
                    Console.WriteLine($"======================");

                    return success;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"RECAPTCHA ERROR: {ex.Message}");
                return false;
            }
        }

        // GET: Account/Register
        public IActionResult Register()
        {
            ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
            return View();
        }

        // POST: Account/Register
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model, string? RecaptchaResponse)
        {
            // Verify reCAPTCHA
            if (string.IsNullOrEmpty(RecaptchaResponse))
            {
                ModelState.AddModelError("", "Please complete the reCAPTCHA verification");
                ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
                return View(model);
            }

            // Validate reCAPTCHA with Google
            var isRecaptchaValid = await ValidateRecaptcha(RecaptchaResponse);
            if (!isRecaptchaValid)
            {
                ModelState.AddModelError("", "reCAPTCHA validation failed. Please try again");
                ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
                return View(model);
            }

            if (!model.AgreeToTerms)
            {
                ModelState.AddModelError("AgreeToTerms", "You must agree to the terms");
            }
            // ADD THIS DEBUGGING CODE HERE
            Console.WriteLine($"=== MODEL STATE CHECK ===");
            Console.WriteLine($"ModelState.IsValid: {ModelState.IsValid}");
            if (!ModelState.IsValid)
            {
                foreach (var key in ModelState.Keys)
                {
                    var errors = ModelState[key].Errors;
                    if (errors.Count > 0)
                    {
                        Console.WriteLine($"Field: {key}");
                        foreach (var error in errors)
                        {
                            Console.WriteLine($"  Error: {error.ErrorMessage}");
                        }
                    }
                }
            }
            Console.WriteLine($"========================");

            if (ModelState.IsValid)
            {
                // Check if email already exists
                var existingUser = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email == model.Email);

                if (existingUser != null)
                {
                    ModelState.AddModelError("Email", "Email is already registered");
                    ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
                    return View(model);
                }

                // Create new customer (auto-generates CUS ID)
                var customer = new Customer
                {
                    UserID = "", // Will be auto-generated by SaveChanges
                    Name = model.Name,
                    Email = model.Email,
                    Phone = model.Phone,
                    Password = BCrypt.Net.BCrypt.HashPassword(model.Password),
                    Profile = "" // No profile picture on registration
                };

                _context.Customers.Add(customer);
                // DEBUGGING
                Console.WriteLine($"=== BEFORE SAVE ===");
                Console.WriteLine($"Customer Name: {customer.Name}");
                Console.WriteLine($"Customer Email: {customer.Email}");
                Console.WriteLine($"Customer ID (before save): {customer.UserID}");

                var result = await _context.SaveChangesAsync();
                // DEBUGGING
                Console.WriteLine($"=== AFTER SAVE ===");
                Console.WriteLine($"SaveChanges Result: {result} record(s) affected");
                Console.WriteLine($"Customer ID (after save): {customer.UserID}");
                Console.WriteLine($"==================");


                TempData["SuccessMessage"] = "Registration successful! Please login.";
                return RedirectToAction("Login");
            }
            ViewBag.RecaptchaSiteKey = _configuration["Recaptcha:SiteKey"];
            return View(model);
        }
        // POST: Account/ChangePassword
        [HttpPost]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
        {
            try
            {
                var userId = HttpContext.Session.GetString("UserId");
                if (string.IsNullOrEmpty(userId))
                {
                    return Json(new { success = false, message = "User not logged in" });
                }

                var user = await _context.Users.FirstOrDefaultAsync(u => u.UserID == userId);
                if (user == null)
                {
                    return Json(new { success = false, message = "User not found" });
                }

                // Verify current password
                if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.Password))
                {
                    return Json(new { success = false, message = "Current password is incorrect" });
                }

                // Verify new password and confirmation match
                if (request.NewPassword != request.ConfirmPassword)
                {
                    return Json(new { success = false, message = "New password and confirmation do not match" });
                }

                // Validate password length
                if (request.NewPassword.Length < 6)
                {
                    return Json(new { success = false, message = "Password must be at least 6 characters long" });
                }

                // Hash and update password
                user.Password = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
                await _context.SaveChangesAsync();

                Console.WriteLine($"=== PASSWORD CHANGED ===");
                Console.WriteLine($"User ID: {userId}");
                Console.WriteLine($"User Email: {user.Email}");
                Console.WriteLine($"Success: Password updated");
                Console.WriteLine($"=======================");

                return Json(new { success = true, message = "Password updated successfully" });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CHANGE PASSWORD ERROR: {ex.Message}");
                return Json(new { success = false, message = "Failed to update password. Please try again." });
            }
        }

        // ========================================
        // FORGOT PASSWORD FUNCTIONALITY
        // ========================================

        // GET: Account/ForgotPassword
        public IActionResult ForgotPassword()
        {
            return View();
        }

        // POST: Send OTP to email
        [HttpPost]
        public async Task<IActionResult> SendResetOTP([FromBody] EmailRequest request)
        {
            try
            {
                var user = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email == request.Email);

                if (user == null)
                {
                    return Json(new { success = false, message = "Email not found in our system" });
                }

                // Generate 6-digit OTP
                var random = new Random();
                var otp = random.Next(100000, 999999).ToString();

                // Store OTP with 5-minute expiry
                otpStore[request.Email] = (otp, DateTime.Now.AddMinutes(5));

                // Send email
                await SendOTPEmail(request.Email, otp, user.Name);

                Console.WriteLine($"=== OTP GENERATED ===");
                Console.WriteLine($"Email: {request.Email}");
                Console.WriteLine($"OTP: {otp}");
                Console.WriteLine($"Expiry: {DateTime.Now.AddMinutes(5)}");
                Console.WriteLine($"====================");

                return Json(new { success = true, message = "Verification code sent to your email" });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"SEND OTP ERROR: {ex.Message}");
                return Json(new { success = false, message = "Failed to send verification code" });
            }
        }

        // POST: Verify OTP
        [HttpPost]
        public IActionResult VerifyResetOTP([FromBody] VerifyOTPRequest request)
        {
            try
            {
                if (!otpStore.ContainsKey(request.Email))
                {
                    return Json(new { success = false, message = "No verification code found for this email" });
                }

                var (storedOtp, expiry) = otpStore[request.Email];

                if (DateTime.Now > expiry)
                {
                    otpStore.Remove(request.Email);
                    return Json(new { success = false, message = "Verification code has expired" });
                }

                if (storedOtp != request.Otp)
                {
                    return Json(new { success = false, message = "Invalid verification code" });
                }

                Console.WriteLine($"=== OTP VERIFIED ===");
                Console.WriteLine($"Email: {request.Email}");
                Console.WriteLine($"====================");

                return Json(new { success = true, message = "Code verified successfully" });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"VERIFY OTP ERROR: {ex.Message}");
                return Json(new { success = false, message = "Verification failed" });
            }
        }

        // POST: Reset Password
        [HttpPost]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
        {
            try
            {
                var user = await _context.Users
                    .FirstOrDefaultAsync(u => u.Email == request.Email);

                if (user == null)
                {
                    return Json(new { success = false, message = "User not found" });
                }

                // Hash the new password
                user.Password = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);

                await _context.SaveChangesAsync();

                // Clean up OTP
                if (otpStore.ContainsKey(request.Email))
                {
                    otpStore.Remove(request.Email);
                }

                Console.WriteLine($"=== PASSWORD RESET ===");
                Console.WriteLine($"Email: {request.Email}");
                Console.WriteLine($"Success: Password updated");
                Console.WriteLine($"======================");

                return Json(new { success = true, message = "Password reset successfully" });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"RESET PASSWORD ERROR: {ex.Message}");
                return Json(new { success = false, message = "Failed to reset password" });
            }
        }

        // Helper method to send OTP email
        private async Task SendOTPEmail(string email, string otp, string userName)
        {
            try
            {
                var smtpServer = _configuration["EmailSettings:SmtpServer"] ?? "smtp.gmail.com";
                var smtpPort = int.Parse(_configuration["EmailSettings:Port"] ?? "587");
                var fromEmail = _configuration["EmailSettings:SenderEmail"];
                var fromPassword = _configuration["EmailSettings:Password"];
                var senderName = _configuration["EmailSettings:SenderName"] ?? "The Mystery Leaf";

                var fromAddress = new MailAddress(fromEmail ?? "noreply@mysteryleaf.com", senderName);
                var toAddress = new MailAddress(email);
                const string subject = "Password Reset - Verification Code";

                string body = $@"
            <div style='font-family: Georgia, serif; max-width: 600px; margin: 0 auto; background: #f5ebd8; padding: 30px; border: 3px solid #8b5a2b; border-radius: 12px;'>
                <div style='text-align: center; margin-bottom: 30px;'>
                    <h1 style='color: #573000; margin: 0;'>THE MYSTERY</h1>
                    <h1 style='color: #ffc600; margin: 0;'>LEAF</h1>
                    <p style='color: #8b5a2b; font-style: italic; margin-top: 10px;'>Where every cup tells a story...</p>
                </div>
                
                <p style='color: #2a1800; font-size: 16px;'>Dear <strong>{userName}</strong>,</p>
                <p style='color: #2a1800;'>We received a request to reset your password. Your verification code is:</p>
                
                <div style='background: white; padding: 25px; text-align: center; border-radius: 12px; margin: 25px 0; border: 2px solid #8b5a2b;'>
                    <h1 style='color: #ffc600; font-size: 48px; letter-spacing: 10px; margin: 0; font-family: monospace;'>{otp}</h1>
                </div>
                
                <div style='background: rgba(255, 198, 0, 0.1); border-left: 4px solid #ffc600; padding: 15px; margin: 20px 0; border-radius: 6px;'>
                    <p style='color: #2a1800; margin: 0;'><strong>⏰ This code will expire in 5 minutes</strong></p>
                </div>
                
                <p style='color: #2a1800; font-size: 14px;'>If you didn't request this password reset, please ignore this email and your password will remain unchanged.</p>
                
                <hr style='border: none; border-top: 2px solid #8b5a2b; margin: 30px 0;'>
                
                <div style='text-align: center;'>
                    <p style='color: #8b5a2b; font-size: 12px; margin: 5px 0;'>The Mystery Leaf Coffee Shop</p>
                    <p style='color: #8b5a2b; font-size: 12px; margin: 5px 0;'>123 Victorian Street, Kuala Lumpur</p>
                    <p style='color: #8b5a2b; font-size: 12px; margin: 5px 0;'>© 2025 The Mystery Leaf. Established 1892.</p>
                </div>
            </div>
        ";

                using (var smtp = new SmtpClient
                {
                    Host = smtpServer,
                    Port = smtpPort,
                    EnableSsl = true,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Credentials = new NetworkCredential(fromEmail, fromPassword)
                })
                {
                    using (var message = new MailMessage(fromAddress, toAddress)
                    {
                        Subject = subject,
                        Body = body,
                        IsBodyHtml = true
                    })
                    {
                        // Use synchronous Send inside async wrapper
                        await Task.Run(() => smtp.Send(message));
                    }
                }

                Console.WriteLine($"=== EMAIL SENT ===");
                Console.WriteLine($"To: {email}");
                Console.WriteLine($"OTP: {otp}");
                Console.WriteLine($"==================");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"EMAIL ERROR: {ex.Message}");
                throw;
            }
        }

        // ========================================
        // END FORGOT PASSWORD FUNCTIONALITY
        // ========================================

        // GET: Account/Profile
        public async Task<IActionResult> Profile()
        {
            var userId = HttpContext.Session.GetString("UserId");
            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login");
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserID == userId);
            if (user == null)
            {
                return RedirectToAction("Login");
            }

            // Pass profile picture to view
            ViewData["UserAvatar"] = user.Profile ?? "";
            ViewData["UserName"] = user.Name;

            return View(user);
        }

        // POST: Account/UpdateProfile
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(UserBase model)
        {
            var userId = HttpContext.Session.GetString("UserId");
            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login");
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserID == userId);
            if (user == null)
            {
                return RedirectToAction("Login");
            }

            // Check if email is being changed and if already taken by another user
            if (user.Email != model.Email)
            {
                var emailExists = await _context.Users
                    .AnyAsync(u => u.Email == model.Email && u.UserID != userId);

                if (emailExists)
                {
                    TempData["ErrorMessage"] = "Email is already in use by another account";
                    return RedirectToAction("Profile");
                }
            }

            // Update user details
            user.Name = model.Name;
            user.Email = model.Email;
            user.Phone = model.Phone;

            await _context.SaveChangesAsync();

            // Update session
            HttpContext.Session.SetString("UserName", user.Name);
            HttpContext.Session.SetString("UserEmail", user.Email);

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

                Response.Cookies.Append("UserName", user.Name, cookieOptions);
                Response.Cookies.Append("UserEmail", user.Email, cookieOptions);
            }

            // SUCCESS MESSAGE
            TempData["SuccessMessage"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        // POST: Account/UploadProfilePicture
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
                var user = await _context.Users.FirstOrDefaultAsync(u => u.UserID == userId);
                if (user != null)
                {
                    user.Profile = imageUrl;
                    await _context.SaveChangesAsync();

                    // CRITICAL: Update session with new avatar
                    HttpContext.Session.SetString("ProfilePicture", imageUrl);
                    HttpContext.Session.SetString("UserAvatar", imageUrl); // Add this line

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

                    Console.WriteLine($"✓ Profile picture updated in session: {imageUrl}");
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



        // GET: Account/Logout
        public IActionResult Logout()
        {
            // Clear session
            HttpContext.Session.Clear();

            // Clear Remember Me cookies
            Response.Cookies.Delete("UserId");
            Response.Cookies.Delete("UserName");
            Response.Cookies.Delete("UserRole");
            Response.Cookies.Delete("UserEmail");
            Response.Cookies.Delete("UserPermissions"); // ADDED: Clear permissions cookie
            Response.Cookies.Delete("ProfilePicture");
            TempData["ClearCart"] = "true";

            return RedirectToAction("Login");
        }
    }


    // ========================================
    // REQUEST MODELS
    // ========================================

    // Model for profile picture upload
    public class ProfilePictureUpload
    {
        public string? ImageData { get; set; }
    }

    // Model for forgot password email request
    public class EmailRequest
    {
        public string Email { get; set; }
    }

    // Model for OTP verification
    public class VerifyOTPRequest
    {
        public string Email { get; set; }
        public string Otp { get; set; }
    }

    // Model for reset password
    public class ResetPasswordRequest
    {
        public string Email { get; set; }
        public string NewPassword { get; set; }
    }
    // Model for change password
    public class ChangePasswordRequest
    {
        public string CurrentPassword { get; set; }
        public string NewPassword { get; set; }
        public string ConfirmPassword { get; set; }
    }
}
