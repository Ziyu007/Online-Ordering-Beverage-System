using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Collections.Generic;
using System.Linq;

namespace Mini_Project.Controllers
{
    public class BaseAuthController : Controller
    {
        // Support both single role (backward compatibility) and multiple roles
        protected string RequiredRole { get; set; } = "";
        protected List<string> AllowedRoles { get; set; } = new List<string>();
        protected List<string> RequiredPermissions { get; set; } = new List<string>();

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            // Skip authentication for Account controller actions
            var controllerName = context.Controller.GetType().Name;
            if (controllerName == "AccountController" ||
                controllerName == "HomeController" ||
                controllerName == "ErrorController")
            {
                base.OnActionExecuting(context);
                return;
            }

            var userId = HttpContext.Session.GetString("UserId");
            var userRole = HttpContext.Session.GetString("UserRole");
            var userPermissions = HttpContext.Session.GetString("UserPermissions") ?? "";

            // Check if user is logged in
            if (string.IsNullOrEmpty(userId))
            {
                // Store the return URL for redirecting back after login
                var returnUrl = context.HttpContext.Request.Path + context.HttpContext.Request.QueryString;
                context.Result = RedirectToAction("Login", "Account", new { returnUrl = returnUrl });
                return;
            }

            // Check if user has access through roles OR permissions
            bool hasAccess = false;

            // Check role access first (either single role or multiple roles)
            if (!string.IsNullOrEmpty(RequiredRole) && userRole == RequiredRole)
            {
                hasAccess = true;
            }
            else if (AllowedRoles.Any() && AllowedRoles.Contains(userRole))
            {
                hasAccess = true;
            }

            // If no role access, check permissions
            if (!hasAccess && RequiredPermissions.Any())
            {
                var userPermsList = userPermissions.Split(',').Select(p => p.Trim()).ToList();
                hasAccess = RequiredPermissions.Any(p => userPermsList.Contains(p));
            }

            // If still no access, deny
            if (!hasAccess)
            {
                string errorMessage = "Access denied.";

                if (AllowedRoles.Any())
                {
                    errorMessage = $"Access denied. Required role(s): {string.Join(", ", AllowedRoles)}";
                }
                else if (!string.IsNullOrEmpty(RequiredRole))
                {
                    errorMessage = $"Access denied. {RequiredRole} privileges required.";
                }
                else if (RequiredPermissions.Any())
                {
                    errorMessage = $"Access denied. Required permission(s): {string.Join(", ", RequiredPermissions)}";
                }

                TempData["ErrorMessage"] = errorMessage;

                // Redirect to appropriate dashboard based on user's role
                context.Result = userRole switch
                {
                    "Administrator" => RedirectToAction("Dashboard", "Admin"),
                    "Staff" => RedirectToAction("Dashboard", "Staff"),
                    _ => RedirectToAction("Index", "Home")
                };
                return;
            }

            base.OnActionExecuting(context);
        }
    }
}