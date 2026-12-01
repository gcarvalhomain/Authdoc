using Authdoc.Application.DTOs;
using Authdoc.Application.Services;
using Authdoc.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Authdoc.Endpoints;

// Sign in with Microsoft. HTTP only: the rules live in MicrosoftSignInService.
public static class EndpointsMicrosoftSignIn
{
    public static void MapMicrosoftSignInEndpoints(this WebApplication app)
    {
        // The web app's button is a plain link to here, not a fetch: the browser must follow the redirect.
        app.MapGet("/api/auth/microsoft/start", async (MicrosoftSignInService microsoftSignInService) =>
            {
                var authorizeUrl = await microsoftSignInService.StartAsync();
                if (authorizeUrl is null)
                {
                    return Results.Redirect(MicrosoftSignInService.ErrorTarget(MicrosoftSignInErrors.Unavailable));
                }

                return Results.Redirect(authorizeUrl.ToString());
            })
            .RequireRateLimiting("login");

        // Microsoft sends the person back here. Every answer is a redirect to the web app page,
        // never an error page; the reason of a failure goes to the log.
        app.MapGet("/api/auth/microsoft/callback", async (string? code, string? state, string? error, MicrosoftSignInService microsoftSignInService) =>
        {
            var target = await microsoftSignInService.CompleteAsync(code, state, error);
            return Results.Redirect(target);
        });

        app.MapPost("/api/auth/microsoft/exchange", async (MicrosoftExchangeRequest request, MicrosoftSignInService microsoftSignInService) =>
            {
                if (string.IsNullOrWhiteSpace(request.Result))
                {
                    return Results.BadRequest(ApiErrors.InvalidRequest);
                }

                var exchange = await microsoftSignInService.ExchangeAsync(request.Result);
                return exchange.Status switch
                {
                    MicrosoftExchangeStatus.SignedIn => Results.Ok(exchange.Session),
                    MicrosoftExchangeStatus.LinkRequired => Results.Conflict(AccountLinkRequiredResponse.From(exchange.Email!)),
                    _ => Results.BadRequest(ApiErrors.MicrosoftResultInvalid)
                };
            })
            .RequireRateLimiting("login");

        app.MapPost("/api/auth/microsoft/link", async (MicrosoftLinkRequest request, MicrosoftSignInService microsoftSignInService) =>
            {
                if (string.IsNullOrWhiteSpace(request.Result))
                {
                    return Results.BadRequest(ApiErrors.InvalidRequest);
                }

                if (string.IsNullOrEmpty(request.Password))
                {
                    return Results.BadRequest(ApiErrors.PasswordRequired);
                }

                var link = await microsoftSignInService.LinkAsync(request.Result, request.Password);
                return link.Status switch
                {
                    MicrosoftLinkStatus.SignedIn => Results.Ok(link.Session),
                    MicrosoftLinkStatus.InvalidCredentials => Results.Json(ApiErrors.InvalidCredentials, statusCode: StatusCodes.Status401Unauthorized),
                    MicrosoftLinkStatus.AlreadyLinked => Results.Conflict(ApiErrors.MicrosoftAlreadyLinked),
                    _ => Results.BadRequest(ApiErrors.MicrosoftResultInvalid)
                };
            })
            .RequireRateLimiting("login");
    }
}
