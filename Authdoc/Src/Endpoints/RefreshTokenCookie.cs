using Authdoc.Application.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace Authdoc.Endpoints;

// The refresh token in an HttpOnly cookie: JavaScript cannot read it, so an XSS bug cannot steal it.
// SameSite=Strict: the browser never sends it from another site, so no other site can refresh
// or end a session (CSRF). The path keeps it on the /api/auth routes only.
public static class RefreshTokenCookie
{
    public const string Name = "authdoc_refresh";
    private const string Path = "/api/auth";

    public static string? Read(HttpContext httpContext)
    {
        return httpContext.Request.Cookies[Name];
    }

    public static void Append(HttpContext httpContext, IHostEnvironment environment, LoginResponse session)
    {
        var options = Options(httpContext, environment);
        options.Expires = new DateTimeOffset(DateTime.SpecifyKind(session.RefreshTokenExpiresAt, DateTimeKind.Utc));
        httpContext.Response.Cookies.Append(Name, session.RefreshToken, options);
    }

    // Tells the browser to drop the cookie, when the session it holds has ended.
    public static void Delete(HttpContext httpContext, IHostEnvironment environment)
    {
        httpContext.Response.Cookies.Delete(Name, Options(httpContext, environment));
    }

    private static CookieOptions Options(HttpContext httpContext, IHostEnvironment environment)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            // Always Secure outside development. On your machine the web app runs on http://localhost.
            Secure = httpContext.Request.IsHttps || !environment.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Path = Path,
            IsEssential = true
        };
    }
}
