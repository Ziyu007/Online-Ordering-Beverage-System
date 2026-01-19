using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Mini_Project.Controllers
{
    public class CustomerAuthController : Controller
    {
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var userId = HttpContext.Session.GetString("UserId");
            var userRole = HttpContext.Session.GetString("UserRole");

            // Check if user is logged in
            if (string.IsNullOrEmpty(userId))
            {
                // Store the return URL so user can be redirected back after login
                var returnUrl = context.HttpContext.Request.Path + context.HttpContext.Request.QueryString;
                context.Result = RedirectToAction("Login", "Account", new { returnUrl });
                return;
            }

            //Redirect admin/staff to their respective dashboards
            if (userRole == "Administrator" || userRole == "Staff")
            {
                TempData["ErrorMessage"] = "This page is for customers only.";

                // Map role to correct controller name
                var controllerName = userRole == "Admin" ? "Admin" : "Staff";
                context.Result = RedirectToAction("Dashboard", controllerName);
                return;
            }

            base.OnActionExecuting(context);
        }
    }
}