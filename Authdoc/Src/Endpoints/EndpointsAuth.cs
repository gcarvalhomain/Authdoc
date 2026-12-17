using System;
using System.Security.Claims;
using Authdoc.Application.DTOs;
using Authdoc.Application.Services;
using Authdoc.Models.Entities;
using Authdoc.Responses;
using Authdoc.Validators;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Authdoc.Endpoints;

public static class EndpointsAuth
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/register", async (RegisterUserRequest request, AuthService authService) =>
            {
                request.Email = EmailValidator.Normalize(request.Email);
                request.Name = request.Name?.Trim() ?? string.Empty;

                var validationError = ValidateRegister(request);
                if (validationError is not null)
                {
                    return Results.BadRequest(validationError);
                }

                var user = await authService.RegisterAsync(request);
                if (user is null)
                {
                    return Results.Conflict(ApiErrors.EmailAlreadyInUse);
                }

                return Results.Created($"/api/users/{user.Id}", user);
            })
            .RequireRateLimiting("register");
        app.MapPost("/api/auth/login", async (LoginRequest request, HttpContext httpContext, IHostEnvironment environment, AuthService authService) =>
        {
            request.Email = EmailValidator.Normalize(request.Email);

            var validationError = ValidateLogin(request);
            if (validationError is not null)
            {
                return Results.BadRequest(validationError);
            }

            var loginResponse = await authService.LoginAsync(request);
            if (loginResponse is null)
            {
                return Results.Json(ApiErrors.InvalidCredentials, statusCode: StatusCodes.Status401Unauthorized);
            }

            RefreshTokenCookie.Append(httpContext, environment, loginResponse);
            return Results.Ok(loginResponse);
        })
        .RequireRateLimiting("login");

        app.MapPut("/api/auth/password", async (ChangePasswordRequest request, ClaimsPrincipal currentUser, HttpContext httpContext, IHostEnvironment environment, AuthService authService) =>
            {
                var validationError = ValidateChangePassword(request);
                if (validationError is not null)
                {
                    return Results.BadRequest(validationError);
                }

                var currentUserId = currentUser.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(currentUserId, out var userId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var result = await authService.ChangePasswordAsync(userId, request);
                if (result == ChangePasswordResult.UserNotFound)
                {
                    return Results.NotFound(ApiErrors.UserNotFound);
                }

                if (result == ChangePasswordResult.WrongCurrentPassword)
                {
                    return Results.BadRequest(ApiErrors.CurrentPasswordIncorrect);
                }

                if (result == ChangePasswordResult.PasswordNotSet)
                {
                    return Results.BadRequest(ApiErrors.PasswordNotSet);
                }

                // Every session ended, this one too, so the cookie holds a dead token.
                RefreshTokenCookie.Delete(httpContext, environment);
                return Results.NoContent();
            })
            .RequireAuthorization()
            .RequireRateLimiting("login");

        // Only for an account with no password (a Microsoft account): it adds a second way to sign in.
        app.MapPost("/api/auth/password/set", async (SetPasswordRequest request, ClaimsPrincipal currentUser, AuthService authService) =>
            {
                var validationError = ValidateSetPassword(request);
                if (validationError is not null)
                {
                    return Results.BadRequest(validationError);
                }

                var currentUserId = currentUser.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(currentUserId, out var userId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var result = await authService.SetPasswordAsync(userId, request);
                if (result == SetPasswordResult.UserNotFound)
                {
                    return Results.NotFound(ApiErrors.UserNotFound);
                }

                if (result == SetPasswordResult.PasswordAlreadySet)
                {
                    return Results.BadRequest(ApiErrors.PasswordAlreadySet);
                }

                return Results.NoContent();
            })
            .RequireAuthorization()
            .RequireRateLimiting("login");

        // The refresh token comes only from the HttpOnly cookie. Any body is ignored.
        app.MapPost("/api/auth/refresh", async (HttpContext httpContext, IHostEnvironment environment, AuthService authService) =>
        {
            var refreshToken = RefreshTokenCookie.Read(httpContext);
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return Results.BadRequest(ApiErrors.RefreshTokenRequired);
            }

            var loginResponse = await authService.RefreshAsync(refreshToken);
            if (loginResponse is null)
            {
                // The token is dead (unknown, used, expired or revoked): the browser can drop the cookie.
                RefreshTokenCookie.Delete(httpContext, environment);
                return Results.Json(ApiErrors.InvalidRefreshToken, statusCode: StatusCodes.Status401Unauthorized);
            }

            RefreshTokenCookie.Append(httpContext, environment, loginResponse);
            return Results.Ok(loginResponse);
        })
        .RequireRateLimiting("refresh");

        // Public, like refresh: the access token may be expired when the user signs out,
        // and the refresh token is the proof of the session. The answer is always 204,
        // so it does not tell whether a token exists.
        app.MapPost("/api/auth/logout", async (HttpContext httpContext, IHostEnvironment environment, AuthService authService) =>
        {
            var refreshToken = RefreshTokenCookie.Read(httpContext);
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return Results.BadRequest(ApiErrors.RefreshTokenRequired);
            }

            await authService.LogoutAsync(refreshToken);
            RefreshTokenCookie.Delete(httpContext, environment);
            return Results.NoContent();
        })
        .RequireRateLimiting("refresh");

        // Reads the user from the database, not from the token: the name and the email
        // in the token can be old, because an admin can change them after the login.
        app.MapGet("/api/auth/me", async (ClaimsPrincipal currentUser, UserService userService) =>
            {
                var currentUserId = currentUser.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(currentUserId, out var userId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var user = await userService.GetByIdAsync(userId);
                if (user is null)
                {
                    return Results.NotFound(ApiErrors.UserNotFound);
                }

                return Results.Ok(user);
            })
            .RequireAuthorization();

        // The user deletes their own account: the user, their documents and files, and every session.
        // First the proof that the account is theirs, then the same delete that an admin uses.
        // The refresh cookie goes too, so the browser keeps nothing of the deleted account.
        app.MapDelete("/api/auth/me", async ([FromBody] DeleteAccountRequest request, ClaimsPrincipal currentUser, HttpContext httpContext, IHostEnvironment environment, AuthService authService, UserService userService) =>
            {
                var currentUserId = currentUser.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(currentUserId, out var userId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var confirmation = await authService.ConfirmAccountDeletionAsync(userId, request);
                switch (confirmation)
                {
                    case ConfirmAccountDeletionResult.UserNotFound:
                        return Results.NotFound(ApiErrors.UserNotFound);
                    case ConfirmAccountDeletionResult.CurrentPasswordRequired:
                        return Results.BadRequest(ApiErrors.CurrentPasswordRequired);
                    case ConfirmAccountDeletionResult.CurrentPasswordIncorrect:
                        return Results.BadRequest(ApiErrors.CurrentPasswordIncorrect);
                    case ConfirmAccountDeletionResult.ConfirmationEmailIncorrect:
                        return Results.BadRequest(ApiErrors.ConfirmationEmailIncorrect);
                }

                var result = await userService.DeleteAsync(userId);
                if (result == DeleteUserResult.UserNotFound)
                {
                    return Results.NotFound(ApiErrors.UserNotFound);
                }

                if (result == DeleteUserResult.LastAdmin)
                {
                    return Results.Conflict(ApiErrors.LastAdmin);
                }

                RefreshTokenCookie.Delete(httpContext, environment);
                return Results.NoContent();
            })
            .RequireAuthorization()
            .RequireRateLimiting("login");
    }

    private static ErrorResponse? ValidateRegister(RegisterUserRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return ApiErrors.EmailRequired;
        }

        if (!EmailValidator.IsValid(request.Email))
        {
            return ApiErrors.EmailInvalid;
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return ApiErrors.NameRequired;
        }

        if (request.Name.Length > User.NameMaxLength)
        {
            return ApiErrors.NameTooLong;
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            return ApiErrors.PasswordRequired;
        }

        if (request.Password.Length < User.PasswordMinLength)
        {
            return ApiErrors.PasswordTooShort;
        }

        if (request.Password.Length > User.PasswordMaxLength)
        {
            return ApiErrors.PasswordTooLong;
        }

        if (request.Password != request.ConfirmationPassword)
        {
            return ApiErrors.PasswordsDoNotMatch;
        }

        return null;
    }

    private static ErrorResponse? ValidateChangePassword(ChangePasswordRequest request)
    {
        if (string.IsNullOrEmpty(request.CurrentPassword))
        {
            return ApiErrors.CurrentPasswordRequired;
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return ApiErrors.PasswordRequired;
        }

        if (request.NewPassword.Length < User.PasswordMinLength)
        {
            return ApiErrors.PasswordTooShort;
        }

        if (request.NewPassword.Length > User.PasswordMaxLength)
        {
            return ApiErrors.PasswordTooLong;
        }

        if (request.NewPassword != request.ConfirmationPassword)
        {
            return ApiErrors.PasswordsDoNotMatch;
        }

        if (request.NewPassword == request.CurrentPassword)
        {
            return ApiErrors.NewPasswordSameAsCurrent;
        }

        return null;
    }

    // Same rules as the sign-up password.
    private static ErrorResponse? ValidateSetPassword(SetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return ApiErrors.PasswordRequired;
        }

        if (request.NewPassword.Length < User.PasswordMinLength)
        {
            return ApiErrors.PasswordTooShort;
        }

        if (request.NewPassword.Length > User.PasswordMaxLength)
        {
            return ApiErrors.PasswordTooLong;
        }

        if (request.NewPassword != request.ConfirmationPassword)
        {
            return ApiErrors.PasswordsDoNotMatch;
        }

        return null;
    }

    private static ErrorResponse? ValidateLogin(LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return ApiErrors.EmailRequired;
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            return ApiErrors.PasswordRequired;
        }

        return null;
    }
}
