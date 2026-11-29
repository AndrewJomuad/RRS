
using Microsoft.AspNetCore.Identity;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Services;

namespace RRS.Web.Middleware;

public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;

        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "SAMEORIGIN";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
        headers["X-XSS-Protection"] = "0";

        if (!context.Request.Path.StartsWithSegments("/api/docs"))
        {
            headers["Content-Security-Policy"] =
                "default-src 'self'; " +
                "img-src 'self' data: https:; " +
                "style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://fonts.googleapis.com; " +
                "font-src 'self' https://fonts.gstatic.com https://cdn.jsdelivr.net data:; " +
                "script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net; " +
                "connect-src 'self'; " +
                "frame-ancestors 'self'; " +
                "base-uri 'self'; " +
                "form-action 'self'";
        }

        await _next(context);
    }
}

public class SessionTimeoutMiddleware
{
    private const string LastSeenKey = "rrs.lastseen";
    private readonly RequestDelegate _next;

    public SessionTimeoutMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        SignInManager<AppUser> signIn,
        ISettingsService settingsService)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var isStaff =
                context.User.IsInRole(Roles.Administrator) ||
                context.User.IsInRole(Roles.Manager) ||
                context.User.IsInRole(Roles.FrontDesk) ||
                context.User.IsInRole(Roles.ReservationAgent);

            var settings = await settingsService.GetAsync(context.RequestAborted);

            var timeout = TimeSpan.FromMinutes(
                isStaff ? settings.StaffSessionMinutes : settings.GuestSessionMinutes);

            var now = DateTime.UtcNow;
            var last = context.Session.GetString(LastSeenKey);

            if (last is not null &&
                DateTime.TryParse(last, null,
                    System.Globalization.DateTimeStyles.RoundtripKind,
                    out var lastSeen))
            {
                if (now - lastSeen > timeout)
                {
                    await signIn.SignOutAsync();
                    context.Session.Clear();

                    if (!context.Request.Path.StartsWithSegments("/api"))
                    {
                        context.Response.Redirect(
                            $"/Account/Login?timeout=1&returnUrl={Uri.EscapeDataString(context.Request.Path + context.Request.QueryString)}");
                        return;
                    }
                }
            }

            context.Session.SetString(LastSeenKey, now.ToString("O"));
        }

        await _next(context);
    }
}
