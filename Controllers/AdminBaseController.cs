using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Http;

namespace StudentRegistrationApp.Controllers
{
    public class AdminBaseController : Controller
    {
        // Add this helper method here
        protected bool IsAdminAuthenticated()
        {
            return !string.IsNullOrEmpty(HttpContext.Session.GetString("AdminAuth"));
        }

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var controller = context.RouteData.Values["controller"]?.ToString();
            var action = context.RouteData.Values["action"]?.ToString();

            if (controller == "Admin" && (action == "Login" || action == "Logout"))
            {
                base.OnActionExecuting(context);
                return;
            }

            // Note: Changed "AdminUser" to "AdminAuth" to match your logic below
            if (string.IsNullOrEmpty(context.HttpContext.Session.GetString("AdminAuth")))
            {
                context.Result = new RedirectToActionResult("Login", "Admin", null);
            }

            base.OnActionExecuting(context);
        }
    }
}