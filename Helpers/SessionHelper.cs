using Microsoft.AspNetCore.Http;

namespace Inventory_Management.Helpers
{
    public static class SessionHelper
    {
        public static bool IsAuthenticated(HttpContext httpContext)
        {
            var isAuth = httpContext.Session.GetString("IsAuthenticated");
            return !string.IsNullOrEmpty(isAuth) && isAuth == "true";
        }

        public static int? GetUserId(HttpContext httpContext)
        {
            var userIdStr = httpContext.Session.GetString("UserId");
            if (int.TryParse(userIdStr, out int userId))
            {
                return userId;
            }
            return null;
        }

        public static string? GetUsername(HttpContext httpContext)
        {
            return httpContext.Session.GetString("Username");
        }

        public static string? GetFullName(HttpContext httpContext)
        {
            return httpContext.Session.GetString("FullName");
        }

        public static void ClearSession(HttpContext httpContext)
        {
            httpContext.Session.Clear();
        }
    }
}