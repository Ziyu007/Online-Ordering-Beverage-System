using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using SelectPdf;

namespace Mini_Project.Services
{
    public class EmailService
    {
        private readonly IConfiguration _configuration;

        public EmailService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task SendWelcomeEmail(string email, string name, string userId, string password, string role)
        {
            try
            {
                Console.WriteLine($"=== EMAIL SERVICE SendWelcomeEmail ===");
                // Get SMTP configuration
                var smtpServer = _configuration["EmailSettings:SmtpServer"] ?? "smtp.gmail.com";

                // Try multiple configuration keys for port
                var smtpPortString = _configuration["EmailSettings:SmtpPort"]
                                     ?? _configuration["EmailSettings:Port"]
                                     ?? "587";

                int smtpPort = 587; // Default value

                // Try to parse the port
                if (!string.IsNullOrEmpty(smtpPortString))
                {
                    if (!int.TryParse(smtpPortString.Trim(), out smtpPort))
                    {
                        Console.WriteLine($"Warning: Could not parse SMTP port '{smtpPortString}'. Using default port 587.");
                        smtpPort = 587;
                    }
                }
                // You have "SmtpUsername" - this is correct
                var smtpUsername = _configuration["EmailSettings:SmtpUsername"];

                // CRITICAL FIX: You have "Password", not "SmtpPassword"!
                var smtpPassword = _configuration["EmailSettings:Password"]; // ← This is the key!

                Console.WriteLine($"Looking for 'Password' key...");
                Console.WriteLine($"Password value is null? {smtpPassword == null}");
                Console.WriteLine($"Password value is empty? {string.IsNullOrEmpty(smtpPassword)}");

                if (string.IsNullOrEmpty(smtpPassword))
                {
                    // Also check if "SmtpPassword" exists as fallback
                    smtpPassword = _configuration["EmailSettings:SmtpPassword"];
                    Console.WriteLine($"Falling back to 'SmtpPassword' key...");
                    Console.WriteLine($"SmtpPassword value is null? {smtpPassword == null}");
                }

                if (string.IsNullOrEmpty(smtpPassword))
                {
                    throw new Exception("Email password is not configured. Check appsettings.json for 'Password' key.");
                }

                var fromEmail = _configuration["EmailSettings:FromEmail"] ??
                               _configuration["EmailSettings:SenderEmail"];

                var fromName = _configuration["EmailSettings:FromName"] ??
                              _configuration["EmailSettings:SenderName"];

                Console.WriteLine($"=== FINAL EMAIL CONFIG ===");
                Console.WriteLine($"SMTP Server: {smtpServer}");
                Console.WriteLine($"SMTP Port: {smtpPort}");
                Console.WriteLine($"SMTP Username: {smtpUsername}");
                Console.WriteLine($"SMTP Password length: {smtpPassword.Length}");
                Console.WriteLine($"SMTP Password first 4: {smtpPassword.Substring(0, Math.Min(4, smtpPassword.Length))}");
                Console.WriteLine($"From Email: {fromEmail}");
                Console.WriteLine($"From Name: {fromName}");
                Console.WriteLine($"To: {email}");

                using (var client = new SmtpClient(smtpServer, smtpPort))
                {
                    client.UseDefaultCredentials = false;
                    client.Credentials = new NetworkCredential(smtpUsername, smtpPassword);
                    client.EnableSsl = true;
                    client.Timeout = 30000;

                    var mailMessage = new MailMessage
                    {
                        From = new MailAddress(fromEmail, fromName),
                        Subject = $"✨ Welcome to Mystery Leaf - Your {role} Account",
                        Body = GenerateModernWelcomeEmail(name, email, userId, password, role),
                        IsBodyHtml = true
                    };

                    mailMessage.To.Add(email);

                    Console.WriteLine($"Sending email...");
                    await client.SendMailAsync(mailMessage);
                    Console.WriteLine($"✓ Email sent to {email}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Email Error: {ex.Message}");
                Console.WriteLine($"Stack Trace: {ex.StackTrace}");
                throw;
            }
        }

        public async Task SendOrderConfirmation(string email, string name, string orderId, decimal amount)
        {
            try
            {
                var smtpServer = _configuration["EmailSettings:SmtpServer"];
                var smtpPort = int.Parse(_configuration["EmailSettings:SmtpPort"]);
                var smtpUsername = _configuration["EmailSettings:SmtpUsername"];
                var smtpPassword = _configuration["EmailSettings:SmtpPassword"];
                var fromEmail = _configuration["EmailSettings:FromEmail"] ?? smtpUsername;
                var fromName = _configuration["EmailSettings:FromName"] ?? "Mystery Leaf";

                using (var client = new SmtpClient(smtpServer, smtpPort))
                {
                    client.UseDefaultCredentials = false;
                    client.Credentials = new NetworkCredential(smtpUsername, smtpPassword);
                    client.EnableSsl = true;

                    var mailMessage = new MailMessage
                    {
                        From = new MailAddress(fromEmail, fromName),
                        Subject = $"📦 Order Confirmation - #{orderId}",
                        Body = GenerateModernOrderEmail(name, orderId, amount),
                        IsBodyHtml = true
                    };

                    mailMessage.To.Add(email);

                    await client.SendMailAsync(mailMessage);
                    Console.WriteLine($"✓ Order confirmation sent to {email}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error sending order email: {ex.Message}");
            }
        }

        private string GenerateModernWelcomeEmail(string name, string email, string userId, string password, string role)
        {
            string roleColor = role.ToLower() == "administrator" ? "#d4af37" : "#8b5a2b";
            string roleIcon = role.ToLower() == "administrator" ? "👑" : "👨‍💼";

            return $@"
<!DOCTYPE html>
<html>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <title>Welcome to Mystery Leaf</title>
    <style>
        /* Modern Victorian Theme */
        body {{
            font-family: 'Georgia', 'Times New Roman', serif;
            line-height: 1.6;
            color: #2c1810;
            background: linear-gradient(135deg, #f8f4e9 0%, #e8e2d2 100%);
            margin: 0;
            padding: 20px;
            min-height: 100vh;
        }}
        
        .email-container {{
            max-width: 700px;
            margin: 0 auto;
            background: white;
            border-radius: 20px;
            overflow: hidden;
            box-shadow: 0 10px 40px rgba(44, 24, 16, 0.15);
            border: 2px solid #8b5a2b;
        }}
        
        .header {{
            background: linear-gradient(135deg, #5d4037 0%, #3e2723 100%);
            padding: 40px 30px;
            text-align: center;
            position: relative;
            overflow: hidden;
        }}
        
        .header::after {{
            content: '';
            position: absolute;
            bottom: 0;
            left: 0;
            right: 0;
            height: 4px;
            background: linear-gradient(90deg, #ffd700 0%, #ffec8b 100%);
        }}
        
        .logo {{
            font-size: 48px;
            color: #ffd700;
            margin-bottom: 15px;
            text-shadow: 0 2px 4px rgba(0,0,0,0.3);
        }}
        
        .title {{
            color: #ffec8b;
            font-size: 32px;
            margin: 0;
            font-weight: 700;
            letter-spacing: 1px;
        }}
        
        .content {{
            padding: 40px;
            background: #fffef9;
        }}
        
        .greeting {{
            font-size: 24px;
            color: #3e2723;
            margin-bottom: 25px;
            padding-bottom: 20px;
            border-bottom: 2px solid #e8e2d2;
        }}
        
        .welcome-text {{
            font-size: 16px;
            color: #5d4037;
            margin-bottom: 30px;
            line-height: 1.8;
        }}
        
        .credentials-card {{
            background: linear-gradient(135deg, #fffef9 0%, #f8f4e9 100%);
            border-radius: 12px;
            padding: 30px;
            margin: 30px 0;
            border: 2px solid #ffd700;
            box-shadow: 0 5px 15px rgba(255, 215, 0, 0.2);
            position: relative;
        }}
        
        .credentials-card::before {{
            content: '';
            position: absolute;
            top: 0;
            left: 0;
            width: 6px;
            height: 100%;
            background: linear-gradient(to bottom, #ffd700, #ffec8b);
            border-radius: 3px 0 0 3px;
        }}
        
        .credentials-title {{
            color: #3e2723;
            font-size: 20px;
            margin-bottom: 25px;
            display: flex;
            align-items: center;
            gap: 10px;
        }}
        
        .credential-item {{
            display: flex;
            align-items: center;
            margin-bottom: 15px;
            padding: 12px 0;
            border-bottom: 1px solid #e8e2d2;
        }}
        
        .credential-label {{
            width: 160px;
            font-weight: 600;
            color: #5d4037;
            font-size: 14px;
            text-transform: uppercase;
            letter-spacing: 0.5px;
        }}
        
        .credential-value {{
            flex: 1;
            color: #3e2723;
            font-weight: 500;
            font-size: 16px;
        }}
        
        .role-badge {{
            display: inline-block;
            padding: 8px 16px;
            background: {roleColor};
            color: white;
            border-radius: 20px;
            font-weight: 600;
            font-size: 14px;
            box-shadow: 0 2px 8px rgba(0,0,0,0.2);
        }}
        
        .password-display {{
            background: #3e2723;
            color: #ffd700 !important;
            padding: 10px 20px;
            border-radius: 8px;
            font-family: 'Courier New', monospace;
            font-size: 16px;
            letter-spacing: 1px;
            border: 1px solid #ffd700;
            display: inline-block;
        }}
        
        .security-box {{
            background: linear-gradient(135deg, rgba(255, 215, 0, 0.15) 0%, rgba(255, 236, 139, 0.15) 100%);
            border-radius: 12px;
            padding: 25px;
            margin: 30px 0;
            border: 2px solid #ffd700;
        }}
        
        .security-title {{
            color: #3e2723;
            font-size: 18px;
            margin-bottom: 15px;
            display: flex;
            align-items: center;
            gap: 10px;
        }}
        
        .action-button {{
            display: inline-block;
            background: linear-gradient(135deg, #ffd700 0%, #ffec8b 100%);
            color: #3e2723 !important;
            padding: 16px 40px;
            text-decoration: none;
            border-radius: 10px;
            font-weight: 700;
            font-size: 16px;
            margin: 20px 0;
            border: 3px solid #ffd700;
            transition: all 0.3s ease;
            box-shadow: 0 4px 15px rgba(255, 215, 0, 0.4);
            text-align: center;
        }}
        
        .action-button:hover {{
            transform: translateY(-2px);
            box-shadow: 0 6px 20px rgba(255, 215, 0, 0.6);
        }}
        
        .info-box {{
            background: #f8f4e9;
            border-radius: 12px;
            padding: 20px;
            margin: 20px 0;
            border-left: 4px solid #ffd700;
        }}
        
        .footer {{
            background: #3e2723;
            color: #ffec8b;
            padding: 30px;
            text-align: center;
            border-top: 2px solid #ffd700;
        }}
        
        .footer::before {{
            content: '';
            display: block;
            height: 4px;
            background: linear-gradient(90deg, #ffd700 0%, #ffec8b 100%);
            margin-bottom: 25px;
        }}
        
        .footer-text {{
            opacity: 0.9;
            font-size: 14px;
            line-height: 1.6;
        }}
        
        .leaf-icon {{
            color: #ffd700;
        }}
        
        @media (max-width: 600px) {{
            .content {{
                padding: 25px;
            }}
            
            .credential-item {{
                flex-direction: column;
                align-items: flex-start;
                gap: 5px;
            }}
            
            .credential-label {{
                width: 100%;
            }}
            
            .action-button {{
                width: 100%;
                padding: 14px 20px;
            }}
        }}
    </style>
</head>
<body>
    <div class='email-container'>
        <!-- Header -->
        <div class='header'>
            <div class='logo'>🍂</div>
            <h1 class='title'>Mystery Leaf</h1>
        </div>
        
        <!-- Content -->
        <div class='content'>
            <div class='greeting'>
                📜&nbsp;Dear&nbsp;<strong style='color: #8b5a2b;'>{name}</strong>,
            </div>
            
            <div class='welcome-text'>
                Welcome to the <strong>Mystery Leaf</strong> family! We're delighted to have you join us as part of our esteemed {role} team. Your account has been meticulously crafted and is now ready for use.
            </div>
            
            <!-- Credentials Card -->
            <div class='credentials-card'>
                <h2 class='credentials-title'>
                    🗝️&nbsp;Your Account Credentials
                </h2>
                
                <div class='credential-item'>
                    <div class='credential-label'>
                        👤&nbsp;Account ID:
                    </div>
                    <div class='credential-value'>
                        {userId}
                    </div>
                </div>
                
                <div class='credential-item'>
                    <div class='credential-label'>
                        📧&nbsp;Email Address:
                    </div>
                    <div class='credential-value'>
                        {email}
                    </div>
                </div>
                
                <div class='credential-item'>
                    <div class='credential-label'>
                        🔐&nbsp;Temporary Password:
                    </div>
                    <div class='credential-value'>
                        <div class='password-display'>
                            🔑&nbsp;{password}
                        </div>
                    </div>
                </div>
                
                <div class='credential-item'>
                    <div class='credential-label'>
                        🎭&nbsp;Account Role:
                    </div>
                    <div class='credential-value'>
                        <span class='role-badge'>
                            {roleIcon}&nbsp;{role}
                        </span>
                    </div>
                </div>
            </div>
            
            <!-- Security Box -->
            <div class='security-box'>
                <h3 class='security-title'>
                    ⚠️&nbsp;Security Instructions
                </h3>
                <ul style='color: #5d4037; margin: 0; padding-left: 20px; font-size: 14px;'>
                    <li style='margin-bottom: 8px;'>🔐&nbsp;Change your password immediately after first login</li>
                    <li style='margin-bottom: 8px;'>⏰&nbsp;This temporary password expires in 7 days</li>
                    <li style='margin-bottom: 8px;'>🛡️&nbsp;Never share your credentials with anyone</li>
                    <li style='margin-bottom: 8px;'>🚪&nbsp;Log out after each session, especially on shared devices</li>
                    <li>👁️&nbsp;Contact system administrator if you notice any suspicious activity</li>
                </ul>
            </div>
            
            <!-- Action Button -->
            <div style='text-align: center; margin: 30px 0;'>
                <a href='https://localhost:7152/Account/Login' class='action-button'>
                    🚪&nbsp;Login to Your Account
                </a>
            </div>
            
            <!-- Additional Info -->
            <div class='info-box'>
                <p><strong>🌿&nbsp;Getting Started</strong></p>
                <p style='color: #5d4037; margin: 10px 0;'>As a {role}, you'll have access to our management system. Take some time to explore the dashboard and familiarize yourself with the features available to your role.</p>
                
                <p style='margin-top: 15px;'><strong>📚&nbsp;Need Help?</strong></p>
                <p style='color: #5d4037;'>Our administrator team is here to assist you. Feel free to reach out if you have any questions or need guidance navigating the system.</p>
            </div>
        </div>
        
        <!-- Footer -->
        <div class='footer'>
            <div class='footer-text'>
                <p style='font-size: 16px; margin-bottom: 10px;'>🍂&nbsp;<strong>Mystery Leaf</strong>&nbsp;- Where Every Page Tells a Story&nbsp;🍂</p>
                <p style='margin: 10px 0; font-size: 12px;'>📍&nbsp;Established 1897&nbsp;|&nbsp;📧&nbsp;enquiriesmysteryleaf@gmail.com</p>
                <hr style='border: none; border-top: 1px solid rgba(255, 236, 139, 0.3); margin: 15px 0;'>
                <p style='font-size: 11px; opacity: 0.8;'>
                    This is an automated message. Please do not reply directly to this email.<br>
                    For assistance, contact your system administrator or email enquiriesmysteryleaf@gmail.com
                </p>
                <p style='font-size: 11px; opacity: 0.8; margin-top: 10px;'>
                    ©&nbsp;{DateTime.Now.Year}&nbsp;Mystery Leaf. Preserving the art of written communication.
                </p>
            </div>
        </div>
    </div>
</body>
</html>
            ";
        }

        private string GenerateModernOrderEmail(string name, string orderId, decimal amount)
        {
            return $@"
<!DOCTYPE html>
<html>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <title>Order Confirmation - Mystery Leaf</title>
    <style>
        /* Modern Victorian Theme */
        body {{
            font-family: 'Georgia', 'Times New Roman', serif;
            line-height: 1.6;
            color: #2c1810;
            background: linear-gradient(135deg, #f8f4e9 0%, #e8e2d2 100%);
            margin: 0;
            padding: 20px;
            min-height: 100vh;
        }}
        
        .email-container {{
            max-width: 700px;
            margin: 0 auto;
            background: white;
            border-radius: 20px;
            overflow: hidden;
            box-shadow: 0 10px 40px rgba(44, 24, 16, 0.15);
            border: 2px solid #8b5a2b;
        }}
        
        .header {{
            background: linear-gradient(135deg, #5d4037 0%, #3e2723 100%);
            padding: 40px 30px;
            text-align: center;
            position: relative;
            overflow: hidden;
        }}
        
        .header::after {{
            content: '';
            position: absolute;
            bottom: 0;
            left: 0;
            right: 0;
            height: 4px;
            background: linear-gradient(90deg, #ffd700 0%, #ffec8b 100%);
        }}
        
        .logo {{
            font-size: 48px;
            color: #ffd700;
            margin-bottom: 15px;
            text-shadow: 0 2px 4px rgba(0,0,0,0.3);
        }}
        
        .title {{
            color: #ffec8b;
            font-size: 32px;
            margin: 0;
            font-weight: 700;
            letter-spacing: 1px;
        }}
        
        .subtitle {{
            color: #ffec8b;
            opacity: 0.9;
            margin-top: 10px;
            font-size: 16px;
        }}
        
        .content {{
            padding: 40px;
            background: #fffef9;
        }}
        
        .greeting {{
            font-size: 24px;
            color: #3e2723;
            margin-bottom: 25px;
            padding-bottom: 20px;
            border-bottom: 2px solid #e8e2d2;
        }}
        
        .thank-you {{
            font-size: 18px;
            color: #5d4037;
            margin-bottom: 30px;
            line-height: 1.8;
            text-align: center;
        }}
        
        .order-card {{
            background: linear-gradient(135deg, #fffef9 0%, #f8f4e9 100%);
            border-radius: 12px;
            padding: 30px;
            margin: 30px 0;
            border: 2px solid #ffd700;
            box-shadow: 0 5px 15px rgba(255, 215, 0, 0.2);
        }}
        
        .order-title {{
            color: #3e2723;
            font-size: 20px;
            margin-bottom: 25px;
            text-align: center;
        }}
        
        .order-id {{
            background: linear-gradient(135deg, #ffd700 0%, #ffec8b 100%);
            color: #3e2723 !important;
            padding: 15px 25px;
            border-radius: 10px;
            font-family: 'Courier New', monospace;
            font-size: 20px;
            letter-spacing: 2px;
            text-align: center;
            margin: 20px 0;
            font-weight: 700;
            border: 2px solid #ffd700;
        }}
        
        .order-details {{
            display: grid;
            grid-template-columns: repeat(2, 1fr);
            gap: 20px;
            margin-bottom: 25px;
        }}
        
        .detail-item {{
            padding: 15px;
            background: white;
            border-radius: 8px;
            border: 1px solid #e8e2d2;
        }}
        
        .detail-label {{
            font-size: 12px;
            color: #8b5a2b;
            text-transform: uppercase;
            letter-spacing: 1px;
            margin-bottom: 5px;
            font-weight: 600;
        }}
        
        .detail-value {{
            font-size: 18px;
            color: #3e2723;
            font-weight: 700;
        }}
        
        .amount-display {{
            color: #2e7d32;
            font-size: 32px;
            font-weight: 800;
            text-align: center;
            margin: 20px 0;
        }}
        
        .status-badge {{
            display: inline-block;
            padding: 10px 20px;
            background: linear-gradient(135deg, #2e7d32 0%, #1b5e20 100%);
            color: white;
            border-radius: 20px;
            font-weight: 700;
            font-size: 14px;
            box-shadow: 0 2px 8px rgba(46, 125, 50, 0.3);
        }}
        
        .next-steps {{
            background: linear-gradient(135deg, rgba(255, 215, 0, 0.15) 0%, rgba(255, 236, 139, 0.15) 100%);
            border-radius: 12px;
            padding: 25px;
            margin: 30px 0;
            border: 2px solid #ffd700;
        }}
        
        .steps-title {{
            color: #3e2723;
            font-size: 18px;
            margin-bottom: 15px;
            display: flex;
            align-items: center;
            gap: 10px;
        }}
        
        .steps-list li {{
            margin-bottom: 10px;
            color: #5d4037;
            line-height: 1.6;
            font-size: 14px;
        }}
        
        .action-button {{
            display: inline-block;
            background: linear-gradient(135deg, #ffd700 0%, #ffec8b 100%);
            color: #3e2723 !important;
            padding: 16px 40px;
            text-decoration: none;
            border-radius: 10px;
            font-weight: 700;
            font-size: 16px;
            margin: 20px 0;
            border: 3px solid #ffd700;
            transition: all 0.3s ease;
            box-shadow: 0 4px 15px rgba(255, 215, 0, 0.4);
            text-align: center;
        }}
        
        .action-button:hover {{
            transform: translateY(-2px);
            box-shadow: 0 6px 20px rgba(255, 215, 0, 0.6);
        }}
        
        .info-box {{
            background: #f8f4e9;
            border-radius: 12px;
            padding: 20px;
            margin: 20px 0;
            border-left: 4px solid #ffd700;
        }}
        
        .footer {{
            background: #3e2723;
            color: #ffec8b;
            padding: 30px;
            text-align: center;
            border-top: 2px solid #ffd700;
        }}
        
        .footer::before {{
            content: '';
            display: block;
            height: 4px;
            background: linear-gradient(90deg, #ffd700 0%, #ffec8b 100%);
            margin-bottom: 25px;
        }}
        
        .footer-text {{
            opacity: 0.9;
            font-size: 14px;
            line-height: 1.6;
        }}
        
        @media (max-width: 600px) {{
            .content {{
                padding: 25px;
            }}
            
            .order-details {{
                grid-template-columns: 1fr;
            }}
            
            .order-id {{
                font-size: 18px;
                padding: 12px 20px;
            }}
            
            .action-button {{
                width: 100%;
                padding: 14px 20px;
            }}
        }}
    </style>
</head>
<body>
    <div class='email-container'>
        <!-- Header -->
        <div class='header'>
            <div class='logo'>🍂</div>
            <h1 class='title'>Order Confirmation</h1>
            <div class='subtitle'>Mystery Leaf - Victorian Stationery</div>
        </div>
        
        <!-- Content -->
        <div class='content'>
            <div class='greeting'>
                Dear&nbsp;<strong style='color: #8b5a2b;'>{name}</strong>,
            </div>
            
            <div class='thank-you'>
                Thank you for choosing <strong>Mystery Leaf</strong>! Your order has been received and is being prepared with the utmost care, as we preserve the tradition of fine paper craftsmanship.
            </div>
            
            <!-- Order Card -->
            <div class='order-card'>
                <h2 class='order-title'>
                    📜&nbsp;Order Details
                </h2>
                
                <div class='order-id'>#{orderId}</div>
                
                <div class='order-details'>
                    <div class='detail-item'>
                        <div class='detail-label'>Order Date</div>
                        <div class='detail-value'>{DateTime.Now:dd MMMM yyyy}</div>
                    </div>
                    
                    <div class='detail-item'>
                        <div class='detail-label'>Order Time</div>
                        <div class='detail-value'>{DateTime.Now:hh:mm tt}</div>
                    </div>
                    
                    <div class='detail-item'>
                        <div class='detail-label'>Total Amount</div>
                        <div class='detail-value'>RM {amount:N2}</div>
                    </div>
                    
                    <div class='detail-item'>
                        <div class='detail-label'>Order Status</div>
                        <div class='detail-value'>
                            <span class='status-badge'>
                                ⚙️&nbsp;Processing
                            </span>
                        </div>
                    </div>
                </div>
                
                <div style='text-align: center; margin: 25px 0;'>
                    <div class='amount-display'>RM {amount:N2}</div>
                    <p style='color: #8b5a2b; font-size: 14px; margin-top: 5px;'>
                        Payment received successfully
                    </p>
                </div>
            </div>
            
            <!-- Next Steps -->
            <div class='next-steps'>
                <h3 class='steps-title'>
                    🗓️&nbsp;What Happens Next?
                </h3>
                <ul class='steps-list' style='margin: 0; padding-left: 20px;'>
                    <li><strong>Order Processing:</strong> Our artisans are preparing your stationery items with traditional craftsmanship (1-2 business days)</li>
                    <li><strong>Quality Check:</strong> Each item undergoes meticulous inspection to ensure perfection</li>
                    <li><strong>Packaging:</strong> Your order will be carefully wrapped in our signature Victorian-style packaging</li>
                    <li><strong>Shipping:</strong> You'll receive tracking information once your order ships (3-5 business days delivery)</li>
                    <li><strong>Delivery:</strong> Our carrier will deliver your package with signature confirmation</li>
                </ul>
            </div>
            
            <!-- Action Button -->
            <div style='text-align: center; margin: 30px 0;'>
                <a href='https://localhost:7152/Order/Track/{orderId}' class='action-button'>
                    🔍&nbsp;Track Your Order
                </a>
            </div>
            
            <!-- Additional Info -->
            <div class='info-box'>
                <p><strong>📞&nbsp;Need Assistance?</strong></p>
                <p style='color: #5d4037; margin: 10px 0;'>Our customer service team is here to help. Contact us at <strong>support@mysteryleaf.com</strong> or call <strong>+60 3-1234 5678</strong> during business hours (9 AM - 6 PM).</p>
                
                <p style='margin-top: 15px;'><strong>💌&nbsp;Return Policy</strong></p>
                <p style='color: #5d4037;'>We accept returns within 14 days for unused items in original packaging. Your satisfaction is our priority.</p>
            </div>
        </div>
        
        <!-- Footer -->
        <div class='footer'>
            <div class='footer-text'>
                <p style='font-size: 16px; margin-bottom: 10px;'>🍂&nbsp;<strong>Mystery Leaf</strong>&nbsp;- Preserving the Art of Written Communication&nbsp;🍂</p>
                <p style='margin: 10px 0; font-size: 12px;'>Thank you for supporting traditional stationery craftsmanship</p>
                <hr style='border: none; border-top: 1px solid rgba(255, 236, 139, 0.3); margin: 15px 0;'>
                <p style='font-size: 11px; opacity: 0.8;'>
                    This is an automated order confirmation. For order inquiries, reply to this email.<br>
                    Order #{orderId} • Processed on {DateTime.Now:dd MMM yyyy HH:mm}
                </p>
                <p style='font-size: 11px; opacity: 0.8; margin-top: 10px;'>
                    ©&nbsp;{DateTime.Now.Year}&nbsp;Mystery Leaf. Each creation tells a story.
                </p>
            </div>
        </div>
    </div>
</body>
</html>
            ";
        }

        public async Task SendInvoiceEmail(string email, string name, string orderId, decimal amount, DateTime orderDate, TimeSpan orderTime, string invoiceHtmlContent = null)
        {
            try
            {
                Console.WriteLine($"=== SENDING INVOICE EMAIL ===");
                Console.WriteLine($"To: {email}");
                Console.WriteLine($"Order ID: {orderId}");

                var smtpServer = _configuration["EmailSettings:SmtpServer"] ?? "smtp.gmail.com";

                var smtpPortString = _configuration["EmailSettings:Port"]?.ToString()
                                    ?? _configuration["EmailSettings:SmtpPort"]?.ToString()
                                    ?? "587";

                if (!int.TryParse(smtpPortString, out int smtpPort))
                {
                    smtpPort = 587;
                }

                var smtpUsername = _configuration["EmailSettings:Username"]
                                  ?? _configuration["EmailSettings:SmtpUsername"]
                                  ?? "enquiriesmysteryleaf@gmail.com";

                var smtpPassword = _configuration["EmailSettings:Password"]
                                  ?? _configuration["EmailSettings:SmtpPassword"];

                if (string.IsNullOrEmpty(smtpPassword))
                {
                    throw new Exception("SMTP password not found. Check EmailSettings:Password in appsettings.json");
                }

                var fromEmail = _configuration["EmailSettings:SenderEmail"]
                               ?? _configuration["EmailSettings:FromEmail"]
                               ?? smtpUsername;

                var fromName = _configuration["EmailSettings:SenderName"]
                              ?? _configuration["EmailSettings:FromName"]
                              ?? "Mystery Leaf";

                Console.WriteLine($"=== EMAIL CONFIGURATION ===");
                Console.WriteLine($"SMTP Server: {smtpServer}");
                Console.WriteLine($"SMTP Port: {smtpPort}");
                Console.WriteLine($"SMTP Username: {smtpUsername}");
                Console.WriteLine($"From Email: {fromEmail}");
                Console.WriteLine($"From Name: {fromName}");
                Console.WriteLine($"HTML content size: {(invoiceHtmlContent?.Length ?? 0)} bytes");

                using (var client = new SmtpClient(smtpServer, smtpPort))
                {
                    client.UseDefaultCredentials = false;
                    client.Credentials = new NetworkCredential(smtpUsername, smtpPassword);
                    client.EnableSsl = true;
                    client.Timeout = 30000;

                    // ============ FIX: Format TimeSpan properly ============
                    string formattedTime = orderTime.ToString(@"hh\:mm");

                    var mailMessage = new MailMessage
                    {
                        From = new MailAddress(fromEmail, fromName),
                        Subject = $"✨📜 Invoice #{orderId} - The Mystery Leaf 📜✨", // More elegant subject
                        Body = invoiceHtmlContent,
                        IsBodyHtml = true
                    };

                    mailMessage.To.Add(email);

                    // Add plain text fallback
                    // In your SendInvoiceEmail method, replace the plainTextBody with this:

                    var plainTextBody = $@"✨📜✨ THE MYSTERY LEAF ✨📜✨

Dear {name},

We sincerely thank you for visiting The Mystery Leaf and entrusting us with your order. 
It has been our pleasure to serve you our enigmatic coffee and tea creations.

📋 ORDER CONFIRMATION #{orderId}
──────────────────────────────────────
• Order ID: #{orderId}
• Date: {orderDate:dd MMMM yyyy}
• Time: {formattedTime}
• Total Amount: RM {amount:F2}

📎 INVOICE ATTACHMENT
──────────────────────────────────────
Your detailed invoice is available as a PDF attachment: 
📄 Invoice_{orderId}.pdf

Please download and review the PDF file for a complete breakdown of your order, 
including item details, customization options, and payment information.

📍 PICKUP INFORMATION
──────────────────────────────────────
Your order will be available for pickup at our location:
47 Enigma Lane, London

⏰ ESTIMATED READY TIME: {formattedTime} (same day)

📞 NEED ASSISTANCE?
──────────────────────────────────────
If you have any questions about your order or need to make changes, 
please don't hesitate to reach out:

• Email: enquiries@mysteryleaf.com
• Phone: +60 12 222 56785
• Hours: Monday-Saturday, 8:00 AM - 9:00 PM

✨ OUR COMMITMENT
──────────────────────────────────────
At The Mystery Leaf, we take pride in crafting each beverage with 
meticulous attention to detail, using only the finest ingredients 
and traditional brewing methods.

Your satisfaction is our highest priority, and we look forward 
to welcoming you back to our mysterious sanctuary soon.

With warm regards,
The Mystery Leaf Team
🍂 Where Every Sip Tells a Story 🍂

──────────────────────────────────────
📍 47 Enigma Lane, London
📧 enquiries@mysteryleaf.com
📞 +60 12 222 56785
⏰ Open Daily: 8:00 AM - 9:00 PM
──────────────────────────────────────
This is an automated message. For immediate assistance, 
please contact us during business hours.

© {DateTime.Now.Year} The Mystery Leaf. All rights reserved.
";

                    var plainTextView = AlternateView.CreateAlternateViewFromString(
                        plainTextBody,
                        null,
                        System.Net.Mime.MediaTypeNames.Text.Plain
                    );
                    mailMessage.AlternateViews.Add(plainTextView);

                    // If HTML content is provided, convert to PDF and attach
                    if (!string.IsNullOrEmpty(invoiceHtmlContent))
                    {
                        try
                        {
                            Console.WriteLine("Converting HTML to PDF using SelectPdf...");
                            Console.WriteLine("Starting HTML to PDF conversion...");

                            var pdfBytes = await ConvertHtmlToPdf(invoiceHtmlContent);
                            var pdfStream = new MemoryStream(pdfBytes);

                            var pdfAttachment = new Attachment(
                                pdfStream,
                                $"Invoice_{orderId}.pdf",
                                "application/pdf"
                            );

                            mailMessage.Attachments.Add(pdfAttachment);
                            Console.WriteLine($"✓ PDF invoice attachment added ({pdfBytes.Length} bytes)");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"✗ Error creating PDF attachment: {ex.Message}");
                            // Fallback: Attach as HTML
                            try
                            {
                                var htmlBytes = System.Text.Encoding.UTF8.GetBytes(invoiceHtmlContent);
                                var ms = new MemoryStream(htmlBytes);
                                var htmlAttachment = new Attachment(ms, $"Invoice_{orderId}.html", "text/html");
                                mailMessage.Attachments.Add(htmlAttachment);
                                Console.WriteLine($"✓ HTML fallback attachment added");
                            }
                            catch (Exception fallbackEx)
                            {
                                Console.WriteLine($"✗ Error with fallback: {fallbackEx.Message}");
                            }
                        }
                    }

                    Console.WriteLine("Sending invoice email...");
                    await client.SendMailAsync(mailMessage);
                    Console.WriteLine($"✓ Invoice email sent to {email}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"✗ Error sending invoice email: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                // Improved error messages
                if (ex.Message.Contains("5.7.8") || ex.Message.Contains("Username and Password not accepted"))
                {
                    throw new Exception("Gmail authentication failed. Please check: 1) Use App Password instead of regular password, 2) Enable 2-factor authentication, 3) Check if 'Less secure apps' is enabled");
                }
                else if (ex.Message.Contains("5.7.1") || ex.Message.Contains("Relay access denied"))
                {
                    throw new Exception("Gmail relay access denied. Account may need additional security verification.");
                }
                else if (ex.Message.Contains("Input string was not in a correct format"))
                {
                    // This should be fixed now with the formattedTime variable
                    throw new Exception("Time formatting error. Please check TimeSpan formatting in email template.");
                }

                throw;
            }
        }

        private async Task<byte[]> ConvertHtmlToPdf(string htmlContent)
        {
            try
            {
                Console.WriteLine("Starting HTML to PDF conversion...");

                // Initialize the HTML to PDF converter
                var converter = new HtmlToPdf();

                // Set PDF page size to match your invoice (A4)
                converter.Options.PdfPageSize = PdfPageSize.A4;
                converter.Options.PdfPageOrientation = PdfPageOrientation.Portrait;

                // Set margins to match your CSS (15mm from your CSS)
                converter.Options.MarginLeft = 15;
                converter.Options.MarginRight = 15;
                converter.Options.MarginTop = 15;
                converter.Options.MarginBottom = 15;

                // Important: Set the width to match your CSS
                converter.Options.WebPageWidth = 794; // 210mm in pixels (210 * 3.78)
                converter.Options.WebPageHeight = 0; // Auto height

                // Enable JavaScript (for any JS in your invoice)
                converter.Options.JavaScriptEnabled = true;

                // Set conversion delay to ensure all content loads
                converter.Options.MinPageLoadTime = 2;
                converter.Options.MaxPageLoadTime = 10;

                // Enable intelligent page breaking
                converter.Options.AutoFitWidth = HtmlToPdfPageFitMode.AutoFit;
                // Try different property name for height auto-fit
                converter.Options.AutoFitHeight = HtmlToPdfPageFitMode.ShrinkOnly;

                // CSS media type - use print style
                converter.Options.CssMediaType = HtmlToPdfCssMediaType.Print;

                // Remove ScreenDpi line if it doesn't exist in your version
                // converter.Options.ScreenDpi = 96; // Comment out or remove this line

                // Instead, try setting the drawing quality
                // converter.Options.DrawingQuality = PdfDrawingQuality.High;

                Console.WriteLine("Converting HTML string to PDF with optimized settings...");

                // Convert HTML string to PDF
                var pdfDocument = converter.ConvertHtmlString(htmlContent);

                Console.WriteLine($"PDF created with {pdfDocument.Pages.Count} pages");

                // Save to memory stream
                using (var ms = new MemoryStream())
                {
                    pdfDocument.Save(ms);
                    pdfDocument.Close();

                    var pdfBytes = ms.ToArray();
                    Console.WriteLine($"PDF generated successfully: {pdfBytes.Length} bytes");

                    return pdfBytes;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error converting HTML to PDF: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                // Try with minimal settings as fallback
                try
                {
                    Console.WriteLine("Trying fallback PDF conversion with minimal settings...");
                    return await ConvertHtmlToPdfMinimal(htmlContent);
                }
                catch (Exception fallbackEx)
                {
                    Console.WriteLine($"Fallback also failed: {fallbackEx.Message}");
                    throw new Exception($"PDF generation failed: {ex.Message}");
                }
            }
        }

        // Minimal settings fallback method
        private async Task<byte[]> ConvertHtmlToPdfMinimal(string htmlContent)
        {
            var converter = new HtmlToPdf();

            // Only essential settings
            converter.Options.PdfPageSize = PdfPageSize.A4;
            converter.Options.PdfPageOrientation = PdfPageOrientation.Portrait;
            converter.Options.MarginLeft = 15;
            converter.Options.MarginRight = 15;
            converter.Options.MarginTop = 15;
            converter.Options.MarginBottom = 15;

            var pdfDocument = converter.ConvertHtmlString(htmlContent);

            using (var ms = new MemoryStream())
            {
                pdfDocument.Save(ms);
                pdfDocument.Close();
                return ms.ToArray();
            }
        }

        // Fallback method with simpler settings
        private async Task<byte[]> ConvertHtmlToPdfFallback(string htmlContent)
        {
            var converter = new HtmlToPdf();

            // Minimal settings for fallback
            converter.Options.PdfPageSize = PdfPageSize.A4;
            converter.Options.PdfPageOrientation = PdfPageOrientation.Portrait;
            converter.Options.MarginLeft = 10;
            converter.Options.MarginRight = 10;
            converter.Options.MarginTop = 10;
            converter.Options.MarginBottom = 10;
            converter.Options.WebPageWidth = 1024;

            var pdfDocument = converter.ConvertHtmlString(htmlContent);

            using (var ms = new MemoryStream())
            {
                pdfDocument.Save(ms);
                pdfDocument.Close();
                return ms.ToArray();
            }
        }
    }
}