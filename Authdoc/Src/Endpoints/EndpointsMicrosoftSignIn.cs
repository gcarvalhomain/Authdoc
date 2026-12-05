using Authdoc.Application.DTOs;
using Authdoc.Application.Services;
using Authdoc.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Authdoc.Endpoints;

// Sign in with Microsoft. HTTP only: the rules live in MicrosoftSignInService.
public static class EndpointsMicrosoftSignIn
{
    // Ties the sign-in to the browser that started it (against login CSRF). HttpOnly: no script reads it.
    // Lax: the browser still sends it when Microsoft sends the person back (a top-level GET).
    private const string BrowserCookieName = "authdoc_microsoft_signin";
    private const string BrowserCookiePath = "/api/auth/microsoft";

    public static void MapMicrosoftSignInEndpoints(this WebApplication app)
    {
        // The web app's button is a plain link to here, not a fetch: the browser must follow the redirect.
        app.MapGet("/api/auth/microsoft/start", async (HttpContext httpContext, IHostEnvironment environment, MicrosoftSignInService microsoftSignInService) =>
            {
                var start = await microsoftSignInService.StartAsync(ReadBrowserCookie(httpContext));
                if (start is null)
                {
                    return Results.Redirect(MicrosoftSignInService.ErrorTarget(MicrosoftSignInErrors.Unavailable));
                }

                httpContext.Response.Cookies.Append(BrowserCookieName, start.BrowserBinding, BrowserCookieOptions(httpContext, environment));
                return Results.Redirect(start.AuthorizeUrl.AbsoluteUri); // ToString() would turn %20 back into raw spaces.
            })
            .RequireRateLimiting("login");

        // Microsoft sends the person back here. Every answer is a redirect to the web app page,
        // never an error page; the reason of a failure goes to the log.
        app.MapGet("/api/auth/microsoft/callback", async (string? code, string? state, string? error, HttpContext httpContext, MicrosoftSignInService microsoftSignInService, ILogger<MicrosoftSignInService> logger) =>
        {
            try
            {
                var target = await microsoftSignInService.CompleteAsync(code, state, error, ReadBrowserCookie(httpContext));
                return Results.Redirect(target);
            }
            catch (Exception exception)
            {
                // The person arrives here in the browser, not through a fetch, so an unexpected error
                // (the database after its retries, for example) still ends on the web app page with a
                // message, instead of the API's JSON 500. The details go to the log, never the code.
                logger.LogError(exception, "The Microsoft callback failed with an unexpected error.");
                return Results.Redirect(MicrosoftSignInService.ErrorTarget(MicrosoftSignInErrors.Failed));
            }
        });

        app.MapPost("/api/auth/microsoft/exchange", async (MicrosoftExchangeRequest request, HttpContext httpContext, IHostEnvironment environment, MicrosoftSignInService microsoftSignInService) =>
            {
                if (string.IsNullOrWhiteSpace(request.Result))
                {
                    return Results.BadRequest(ApiErrors.InvalidRequest);
                }

                var exchange = await microsoftSignInService.ExchangeAsync(request.Result, ReadBrowserCookie(httpContext));
                if (exchange.Status == MicrosoftExchangeStatus.SignedIn)
                {
                    DeleteBrowserCookie(httpContext, environment); // The sign-in is over.
                }

                return exchange.Status switch
                {
                    MicrosoftExchangeStatus.SignedIn => SignedIn(httpContext, environment, exchange.Session!),
                    MicrosoftExchangeStatus.LinkRequired => Results.Conflict(AccountLinkRequiredResponse.From(exchange.Email!)),
                    MicrosoftExchangeStatus.AlreadyLinked => Results.Conflict(ApiErrors.MicrosoftAlreadyLinked),
                    _ => Results.BadRequest(ApiErrors.MicrosoftResultInvalid)
                };
            })
            .RequireRateLimiting("login");

        app.MapPost("/api/auth/microsoft/link", async (MicrosoftLinkRequest request, HttpContext httpContext, IHostEnvironment environment, MicrosoftSignInService microsoftSignInService) =>
            {
                if (string.IsNullOrWhiteSpace(request.Result))
                {
                    return Results.BadRequest(ApiErrors.InvalidRequest);
                }

                if (string.IsNullOrEmpty(request.Password))
                {
                    return Results.BadRequest(ApiErrors.PasswordRequired);
                }

                var link = await microsoftSignInService.LinkAsync(request.Result, request.Password, ReadBrowserCookie(httpContext));
                if (link.Status == MicrosoftLinkStatus.SignedIn)
                {
                    DeleteBrowserCookie(httpContext, environment);
                }

                return link.Status switch
                {
                    MicrosoftLinkStatus.SignedIn => SignedIn(httpContext, environment, link.Session!),
                    MicrosoftLinkStatus.InvalidCredentials => Results.Json(ApiErrors.InvalidCredentials, statusCode: StatusCodes.Status401Unauthorized),
                    MicrosoftLinkStatus.AlreadyLinked => Results.Conflict(ApiErrors.MicrosoftAlreadyLinked),
                    _ => Results.BadRequest(ApiErrors.MicrosoftResultInvalid)
                };
            })
            .RequireRateLimiting("login");
    }

    // A new session: its refresh token also goes to the cookie, as on a password sign-in.
    private static IResult SignedIn(HttpContext httpContext, IHostEnvironment environment, LoginResponse session)
    {
        RefreshTokenCookie.Append(httpContext, environment, session);
        return Results.Ok(session);
    }

    private static string? ReadBrowserCookie(HttpContext httpContext)
    {
        return httpContext.Request.Cookies[BrowserCookieName];
    }

    private static CookieOptions BrowserCookieOptions(HttpContext httpContext, IHostEnvironment environment)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            // Always Secure outside development. On your machine the web app runs on http://localhost.
            Secure = httpContext.Request.IsHttps || !environment.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Path = BrowserCookiePath,
            MaxAge = TimeSpan.FromMinutes(10), // As long as the attempt and the result.
            IsEssential = true
        };
    }

    private static void DeleteBrowserCookie(HttpContext httpContext, IHostEnvironment environment)
    {
        httpContext.Response.Cookies.Delete(BrowserCookieName, BrowserCookieOptions(httpContext, environment));
    }
}
