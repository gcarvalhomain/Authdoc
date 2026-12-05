using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Authdoc.Application.DTOs;
using Authdoc.Data;
using Authdoc.Models.Entities;
using Authdoc.Validators;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using LoginRequest = Authdoc.Application.DTOs.LoginRequest;

namespace Authdoc.Application.Services;

public class AuthService
{
    public const string SecurityStampClaimType = "security_stamp"; // It is the name of the claim that carries the user's security stamp in the token.

    // How many times the reuse revoke tries again when another request changes the same tokens at the same moment.
    private const int MaxReuseRevokeAttempts = 3;

    private readonly ManagerDbContext _context;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthService> _logger;

    public AuthService(ManagerDbContext context, IPasswordHasher<User> passwordHasher, IConfiguration configuration, ILogger<AuthService> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _configuration = configuration;
        _logger = logger; // It writes the warning when a reused refresh token is detected.
    }


    public async Task<UserResponse?> RegisterAsync(RegisterUserRequest request)
    {
        var emailExists = await _context.Users.AnyAsync(user => user.Email == request.Email);
        if (emailExists)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var user = new User
        {
            Name = request.Name,
            Email = request.Email,
            CreatedAt = now,
            UpdatedAt = now
        };

        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);
        _context.Users.Add(user);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            return null;
        }

        return UserResponse.From(user);
    }

    public async Task<LoginResponse?> LoginAsync(LoginRequest request)
    {
        // No saved password is longer than the limit, so this one cannot be right.
        // Stop here, before the slow hashing work.
        if (request.Password.Length > User.PasswordMaxLength)
        {
            return null;
        }

        var user = await _context.Users
            .Include(user => user.ExternalLogins)
            .FirstOrDefaultAsync(user => user.Email == request.Email);
        if (user is null)
        {
            // Hash anyway, so a login takes about the same time when the email does not exist.
            _passwordHasher.HashPassword(new User(), request.Password);
            return null;
        }

        if (user.PasswordHash is null)
        {
            // The account signs in with Microsoft only. Hash anyway, so the answer does not tell that it exists.
            _passwordHasher.HashPassword(new User(), request.Password);
            return null;
        }

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return null;
        }

        return await CreateSessionAsync(user);
    }

    public async Task<LoginResponse?> RefreshAsync(string refreshToken)
    {
        var tokenHash = TokenHash.Compute(refreshToken);
        var storedToken = await _context.RefreshTokens
            .Include(token => token.User)
            .ThenInclude(user => user.ExternalLogins)
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash);

        if (storedToken is null)
        {
            return null;
        }

        // A normal client never sends a used token again, so a rotated token that comes back
        // means that someone has a copy of it (the user or an attacker already has its successor).
        if (storedToken.RevokeReason == RefreshTokenRevokeReason.Rotated)
        {
            if (IsReuseAlarm(storedToken, DateTime.UtcNow))
            {
                await EndAllSessionsAfterReuseAsync(storedToken.UserId, storedToken.Id); // It is for a stolen refresh token to end the attacker's session too.
            }

            return null; // The same 401 as any invalid token, so the caller does not learn whether the reuse was detected.
        }

        // Expired, or revoked by a logout or a password change: not a sign of theft, only invalid.
        if (!storedToken.IsActive(DateTime.UtcNow))
        {
            return null;
        }

        storedToken.RevokedAt = DateTime.UtcNow;
        storedToken.RevokeReason = RefreshTokenRevokeReason.Rotated; // It marks the token as used, so a later reuse can be detected.

        try
        {
            await _context.SaveChangesAsync(); // It saves the revoke first, so only the request that wins it creates a session.
        }
        catch (DbUpdateConcurrencyException)
        {
            return null; // It is for one refresh token to create only one new session, even with two requests at the same time.
        }

        return await CreateSessionAsync(storedToken.User);
    }

    // Ends one session: the refresh token of this device stops working.
    // The other sessions of the user stay active. An unknown, expired or already
    // revoked token is not an error, because the result is the same: that token
    // cannot be used anymore.
    public async Task LogoutAsync(string refreshToken)
    {
        var tokenHash = TokenHash.Compute(refreshToken);
        var storedToken = await _context.RefreshTokens
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash);

        if (storedToken is null || storedToken.RevokedAt is not null)
        {
            return;
        }

        storedToken.RevokedAt = DateTime.UtcNow;
        storedToken.RevokeReason = RefreshTokenRevokeReason.Logout; // A logged-out token that comes back is not treated as theft.

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // It ignores the conflict, because another request already revoked this token and that is the goal.
        }
    }

    // Decides if a rotated token that came back is a sign of theft, or only an invalid token.
    private bool IsReuseAlarm(RefreshToken rotatedToken, DateTime now)
    {
        // An expired token ends nothing. Without this, anyone with an old token of a user
        // could sign that user out on every device, again and again.
        if (rotatedToken.ExpiresAt <= now)
        {
            return false;
        }

        // A token used again a few seconds after its rotation is most likely a race or a retry:
        // two tabs that refreshed together, or a refresh whose answer was lost on the network.
        var graceSeconds = Math.Max(0, _configuration.GetValue("Jwt:RefreshTokenReuseGraceSeconds", 10));
        return rotatedToken.RevokedAt < now.AddSeconds(-graceSeconds);
    }

    // A rotated refresh token came back. Every active refresh token of the user is revoked, and a
    // new security stamp makes every access token stop working, so the attacker loses access too.
    private async Task EndAllSessionsAfterReuseAsync(Guid userId, Guid reusedTokenId)
    {
        for (var attempt = 1; ; attempt++)
        {
            var now = DateTime.UtcNow;
            var user = await _context.Users.FirstOrDefaultAsync(user => user.Id == userId);
            var reusedToken = await _context.RefreshTokens.FirstOrDefaultAsync(token => token.Id == reusedTokenId);

            // Another request already fired the alarm for this token, or the user was deleted.
            if (user is null || reusedToken?.RevokeReason != RefreshTokenRevokeReason.Rotated)
            {
                return;
            }

            // It is for each token to fire the alarm only once, so an old token is not a button that signs the user out forever.
            reusedToken.RevokeReason = RefreshTokenRevokeReason.ReuseDetected;

            var activeTokens = await _context.RefreshTokens
                .Where(token => token.UserId == userId && token.RevokedAt == null)
                .ToListAsync();

            foreach (var token in activeTokens)
            {
                token.RevokedAt = now;
                token.RevokeReason = RefreshTokenRevokeReason.ReuseDetected;
            }

            user.SecurityStamp = Guid.NewGuid(); // It is for the access tokens made from the stolen token to stop working at once.

            try
            {
                await _context.SaveChangesAsync();
                break;
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxReuseRevokeAttempts)
            {
                // Another request revoked one of these tokens at the same moment: read them again and retry.
                _context.ChangeTracker.Clear();
            }
        }

        // Only the user id is written: a token never goes to the log.
        _logger.LogWarning("A used refresh token was sent again for user {UserId}. Every session of the user was ended.", userId);
    }

    public async Task<ChangePasswordResult> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
    {
        var user = await _context.Users.FirstOrDefaultAsync(user => user.Id == userId);
        if (user is null)
        {
            return ChangePasswordResult.UserNotFound;
        }

        if (user.PasswordHash is null)
        {
            return ChangePasswordResult.PasswordNotSet;
        }

        // Same reason as in LoginAsync: a too long password cannot be right, so it is not hashed.
        if (request.CurrentPassword.Length > User.PasswordMaxLength)
        {
            return ChangePasswordResult.WrongCurrentPassword;
        }

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword);
        if (result == PasswordVerificationResult.Failed)
        {
            return ChangePasswordResult.WrongCurrentPassword;
        }

        var now = DateTime.UtcNow;
        user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
        user.SecurityStamp = Guid.NewGuid(); // It is for a stolen access token to stop working after a password change.
        user.UpdatedAt = now;

        var activeTokens = await _context.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ToListAsync();

        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
            token.RevokeReason = RefreshTokenRevokeReason.PasswordChange; // An old device that tries this token later is not treated as theft.
        }

        await _context.SaveChangesAsync();
        return ChangePasswordResult.Success;
    }

    // Before an account is deleted, the person proves it is theirs, so a stolen access token alone cannot delete it.
    // An account with a password needs the password. An account without one (a Microsoft account) has nothing
    // secret to ask for here, so the person types the account email, which at least stops a click by mistake.
    public async Task<ConfirmAccountDeletionResult> ConfirmAccountDeletionAsync(Guid userId, DeleteAccountRequest request)
    {
        var user = await _context.Users.FirstOrDefaultAsync(user => user.Id == userId);
        if (user is null)
        {
            return ConfirmAccountDeletionResult.UserNotFound;
        }

        if (user.PasswordHash is null)
        {
            return EmailValidator.Normalize(request.Email) == user.Email
                ? ConfirmAccountDeletionResult.Confirmed
                : ConfirmAccountDeletionResult.ConfirmationEmailIncorrect;
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            return ConfirmAccountDeletionResult.CurrentPasswordRequired;
        }

        // Same reason as in LoginAsync: a too long password cannot be right, so it is not hashed.
        if (request.Password.Length > User.PasswordMaxLength)
        {
            return ConfirmAccountDeletionResult.CurrentPasswordIncorrect;
        }

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        return result == PasswordVerificationResult.Failed
            ? ConfirmAccountDeletionResult.CurrentPasswordIncorrect
            : ConfirmAccountDeletionResult.Confirmed;
    }

    // Gives a password to an account that has none (a Microsoft account), as a second way to sign in.
    public async Task<SetPasswordResult> SetPasswordAsync(Guid userId, SetPasswordRequest request)
    {
        var user = await _context.Users.FirstOrDefaultAsync(user => user.Id == userId);
        if (user is null)
        {
            return SetPasswordResult.UserNotFound;
        }

        if (user.PasswordHash is not null)
        {
            return SetPasswordResult.PasswordAlreadySet;
        }

        // The security stamp stays: there was no password, so no session has to end.
        user.PasswordHash = _passwordHasher.HashPassword(user, request.NewPassword);
        user.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return SetPasswordResult.Success;
    }

    // Public, so a Microsoft sign-in gets the same session as a password sign-in. Load user.ExternalLogins first.
    public async Task<LoginResponse> CreateSessionAsync(User user)
    {
        var refreshToken = GenerateRefreshToken();
        var refreshExpirationInDays = _configuration.GetValue("Jwt:RefreshTokenExpirationInDays", 7);
        var now = DateTime.UtcNow;

        var storedToken = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = TokenHash.Compute(refreshToken),
            CreatedAt = now,
            ExpiresAt = now.AddDays(refreshExpirationInDays)
        };

        _context.RefreshTokens.Add(storedToken);
        await _context.SaveChangesAsync();

        var (accessToken, accessExpiresAt) = GenerateJwtToken(user);

        return new LoginResponse
        {
            Token = accessToken,
            ExpiresAt = accessExpiresAt,
            RefreshToken = refreshToken,
            RefreshTokenExpiresAt = storedToken.ExpiresAt,
            User = UserResponse.From(user)
        };
    }

    private static string GenerateRefreshToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    }

    private (string Token, DateTime ExpiresAt) GenerateJwtToken(User user)
    {
        var key = _configuration["Jwt:Key"];
        var issuer = _configuration["Jwt:Issuer"];
        var audience = _configuration["Jwt:Audience"];
        var expirationInMinutes = int.Parse(_configuration["Jwt:ExpirationInMinutes"]!);

        var expiresAt = DateTime.UtcNow.AddMinutes(expirationInMinutes);

        var claims = new List<Claim>
        {
            new  Claim(ClaimTypes.Role, user.Role.ToString()),
            new (ClaimTypes.NameIdentifier, user.Id.ToString()),
            new (ClaimTypes.Name, user.Name),
            new (ClaimTypes.Email, user.Email),
            new (SecurityStampClaimType, user.SecurityStamp.ToString()) // It writes the current stamp in the token, so the API can compare it later.
        };
        var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key!));
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials
        );

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}

public enum ConfirmAccountDeletionResult
{
    Confirmed,
    UserNotFound,
    CurrentPasswordRequired,
    CurrentPasswordIncorrect,
    ConfirmationEmailIncorrect
}

public enum ChangePasswordResult
{
    Success,
    UserNotFound,
    WrongCurrentPassword,
    PasswordNotSet
}

public enum SetPasswordResult
{
    Success,
    UserNotFound,
    PasswordAlreadySet
}
