using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Authdoc.Application.DTOs;
using Authdoc.Data;
using Authdoc.Identity;
using Authdoc.Models.Entities;
using Authdoc.Validators;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Authdoc.Application.Services;

// Sign in with Microsoft, run on the server (OpenID Connect code flow with PKCE).
// The browser only follows redirects and gets a one-time result code; Microsoft's tokens stay here.
public class MicrosoftSignInService
{
    // The web app page that finishes the flow. The callback only ever redirects here, so there is no open redirect.
    public const string CallbackPagePath = "/sign-in/microsoft";
    public const int MaxFailedLinkAttempts = 5;

    private static readonly TimeSpan AttemptLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ResultLifetime = TimeSpan.FromMinutes(10);

    private readonly ManagerDbContext _context;
    private readonly IMicrosoftIdentityClient _microsoft;
    private readonly MicrosoftSignInOptions _options;
    private readonly AuthService _authService;
    private readonly IPasswordHasher<User> _passwordHasher;
    private readonly ILogger<MicrosoftSignInService> _logger;

    public MicrosoftSignInService(
        ManagerDbContext context,
        IMicrosoftIdentityClient microsoft,
        IOptions<MicrosoftSignInOptions> options,
        AuthService authService,
        IPasswordHasher<User> passwordHasher,
        ILogger<MicrosoftSignInService> logger)
    {
        _context = context;
        _microsoft = microsoft;
        _options = options.Value;
        _authService = authService; // It makes the same session as a password sign-in.
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    public static string ErrorTarget(string reason) => $"{CallbackPagePath}#error={reason}";

    // Saves a new attempt and returns the Microsoft sign-in page plus the browser binding, which the
    // endpoint puts in a cookie. Null when the feature is off. A binding the browser already has is
    // kept, so a double click does not leave the browser with the cookie of the other attempt.
    public async Task<MicrosoftSignInStart?> StartAsync(string? currentBrowserBinding)
    {
        if (!_options.IsConfigured)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        await RemoveExpiredAttemptsAsync(now);

        var browserBinding = IsWellFormedRandomValue(currentBrowserBinding) ? currentBrowserBinding! : CreateRandomValue();
        var state = CreateRandomValue(); // It ties the callback to this attempt (against forged callbacks).
        var nonce = CreateRandomValue(); // It ties the ID token to this attempt (against replayed tokens).
        var codeVerifier = CreateRandomValue(); // PKCE: only this server can redeem the code.
        var codeChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        _context.MicrosoftSignIns.Add(new MicrosoftSignIn
        {
            StateHash = TokenHash.Compute(state),
            BrowserBindingHash = TokenHash.Compute(browserBinding),
            Nonce = nonce,
            CodeVerifier = codeVerifier,
            CreatedAt = now,
            ExpiresAt = now.Add(AttemptLifetime)
        });
        await _context.SaveChangesAsync();

        return new MicrosoftSignInStart(_microsoft.BuildAuthorizeUrl(state, nonce, codeChallenge), browserBinding);
    }

    // Microsoft sends the person back here. Returns where to send the browser:
    // the web app page with "#result=<one-time code>" or "#error=<reason>".
    // browserBinding is the cookie of the browser that opened the callback.
    public async Task<string> CompleteAsync(string? code, string? state, string? error, string? browserBinding)
    {
        var now = DateTime.UtcNow;
        MicrosoftSignIn? attempt = null;
        if (!string.IsNullOrEmpty(state))
        {
            var stateHash = TokenHash.Compute(state);
            attempt = await _context.MicrosoftSignIns.FirstOrDefaultAsync(signIn => signIn.StateHash == stateHash);
        }

        if (attempt is null || attempt.UsedAt is not null || attempt.ExpiresAt <= now)
        {
            _logger.LogWarning("Microsoft callback refused: the sign-in attempt is unknown, already used or expired.");
            return error == "access_denied" ? ErrorTarget(MicrosoftSignInErrors.Cancelled) : ErrorTarget(MicrosoftSignInErrors.Failed);
        }

        // Another browser (a link that someone sent): refused, and the attempt is left untouched for its own browser.
        if (!IsSameBrowser(attempt, browserBinding))
        {
            _logger.LogWarning("Microsoft callback refused: it was opened in another browser than the one that started the sign-in.");
            return ErrorTarget(MicrosoftSignInErrors.Failed);
        }

        // Used before Microsoft is called: a reload or a second tab with the same URL gets nothing.
        attempt.UsedAt = now;
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ErrorTarget(MicrosoftSignInErrors.Failed); // Another request used the same attempt first.
        }

        if (!string.IsNullOrEmpty(error))
        {
            // "access_denied": the person said no at Microsoft. Only the error code goes to the log.
            _logger.LogInformation("Microsoft sign-in ended at Microsoft with {Error}.", error);
            return ErrorTarget(error == "access_denied" ? MicrosoftSignInErrors.Cancelled : MicrosoftSignInErrors.Failed);
        }

        if (string.IsNullOrEmpty(code))
        {
            return ErrorTarget(MicrosoftSignInErrors.Failed);
        }

        var identity = await _microsoft.RedeemCodeAsync(code, attempt.CodeVerifier, attempt.Nonce);
        if (identity is null)
        {
            return ErrorTarget(MicrosoftSignInErrors.Failed);
        }

        var outcomeError = await DecideOutcomeAsync(attempt, identity, now);
        if (outcomeError is not null)
        {
            return ErrorTarget(outcomeError);
        }

        var resultCode = CreateRandomValue();
        attempt.ResultCodeHash = TokenHash.Compute(resultCode);
        attempt.ResultExpiresAt = now.Add(ResultLifetime);

        try
        {
            // One save: a new user, its Microsoft link and the result exist together or not at all.
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            // Two tabs finished the first sign-in of the same identity or email at the same moment.
            _logger.LogWarning("Microsoft sign-in refused: another request created the same account or link first.");
            return ErrorTarget(MicrosoftSignInErrors.Failed);
        }

        return $"{CallbackPagePath}#result={resultCode}";
    }

    // Trades the one-time result for a session (cases 1 and 2), or tells that a password is needed (case 3).
    public async Task<MicrosoftExchangeResult> ExchangeAsync(string resultCode, string? browserBinding)
    {
        var now = DateTime.UtcNow;
        var attempt = await FindUsableResultAsync(resultCode, browserBinding, now);
        if (attempt is null)
        {
            return new MicrosoftExchangeResult(MicrosoftExchangeStatus.Invalid, null, null);
        }

        if (attempt.Outcome == MicrosoftSignInOutcome.LinkRequired)
        {
            // An account with another Microsoft identity cannot be linked: say so now, instead of
            // asking for a password (that account may not even have one). LinkAsync checks it again.
            var accountHasMicrosoft = await _context.ExternalLogins.AnyAsync(login =>
                login.UserId == attempt.UserId && login.Provider == ExternalLogin.MicrosoftProvider);
            if (accountHasMicrosoft)
            {
                return new MicrosoftExchangeResult(MicrosoftExchangeStatus.AlreadyLinked, null, null);
            }

            // The result stays alive for the password step.
            return new MicrosoftExchangeResult(MicrosoftExchangeStatus.LinkRequired, null, attempt.PendingEmail);
        }

        var user = await _context.Users
            .Include(user => user.ExternalLogins)
            .FirstOrDefaultAsync(user => user.Id == attempt.UserId);
        if (user is null)
        {
            return new MicrosoftExchangeResult(MicrosoftExchangeStatus.Invalid, null, null); // Deleted in the meantime.
        }

        if (!await TryUseResultAsync(attempt, now))
        {
            return new MicrosoftExchangeResult(MicrosoftExchangeStatus.Invalid, null, null);
        }

        var session = await _authService.CreateSessionAsync(user);
        return new MicrosoftExchangeResult(MicrosoftExchangeStatus.SignedIn, session, null);
    }

    // Case 3: the email belongs to an account. The account's password links Microsoft to it.
    public async Task<MicrosoftLinkResult> LinkAsync(string resultCode, string password, string? browserBinding)
    {
        var now = DateTime.UtcNow;
        var attempt = await FindUsableResultAsync(resultCode, browserBinding, now);
        if (attempt is null || attempt.Outcome != MicrosoftSignInOutcome.LinkRequired || attempt.PendingProviderKey is null)
        {
            return new MicrosoftLinkResult(MicrosoftLinkStatus.Invalid, null);
        }

        var user = await _context.Users
            .Include(user => user.ExternalLogins)
            .FirstOrDefaultAsync(user => user.Id == attempt.UserId);
        if (user is null)
        {
            return new MicrosoftLinkResult(MicrosoftLinkStatus.Invalid, null);
        }

        // One Microsoft identity per account. A second one is not linked, even with the right password.
        if (user.ExternalLogins.Any(login => login.Provider == ExternalLogin.MicrosoftProvider))
        {
            return new MicrosoftLinkResult(MicrosoftLinkStatus.AlreadyLinked, null);
        }

        if (!IsRightPassword(user, password))
        {
            attempt.FailedLinkAttempts++;
            await _context.SaveChangesAsync();
            return new MicrosoftLinkResult(MicrosoftLinkStatus.InvalidCredentials, null);
        }

        attempt.ResultUsedAt = now;
        // Added through the DbSet: the Id is already set, so EF would take a login added only to
        // user.ExternalLogins for an existing row and never insert it.
        _context.ExternalLogins.Add(new ExternalLogin
        {
            UserId = user.Id,
            Provider = ExternalLogin.MicrosoftProvider,
            ProviderKey = attempt.PendingProviderKey,
            CreatedAt = now
        });

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return new MicrosoftLinkResult(MicrosoftLinkStatus.Invalid, null); // Another request used the result first.
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            return new MicrosoftLinkResult(MicrosoftLinkStatus.Invalid, null); // The identity was linked to an account in the meantime.
        }

        var session = await _authService.CreateSessionAsync(user);
        return new MicrosoftLinkResult(MicrosoftLinkStatus.SignedIn, session);
    }

    // Fills the attempt's outcome (the three cases). Returns an error reason, or null when there is a result.
    private async Task<string?> DecideOutcomeAsync(MicrosoftSignIn attempt, MicrosoftIdentity identity, DateTime now)
    {
        // Case 1: the identity is already linked. The email does not matter: it may have changed at Microsoft.
        var link = await _context.ExternalLogins.FirstOrDefaultAsync(login =>
            login.Provider == ExternalLogin.MicrosoftProvider && login.ProviderKey == identity.ProviderKey);
        if (link is not null)
        {
            attempt.Outcome = MicrosoftSignInOutcome.SignIn;
            attempt.UserId = link.UserId;
            return null;
        }

        // A new identity needs an email that Microsoft proved; otherwise it could take another person's account.
        if (identity.Email is null || !identity.EmailVerified)
        {
            return MicrosoftSignInErrors.EmailNotVerified;
        }

        var email = EmailValidator.Normalize(identity.Email); // Lowercase, like every saved email.
        if (!EmailValidator.IsValid(email))
        {
            _logger.LogWarning("Microsoft sign-in refused: the Microsoft email is not a valid Authdoc email.");
            return MicrosoftSignInErrors.Failed;
        }

        // Case 3: the email belongs to an account. Nothing is linked until its password is proven.
        var existingUser = await _context.Users.FirstOrDefaultAsync(user => user.Email == email);
        if (existingUser is not null)
        {
            attempt.Outcome = MicrosoftSignInOutcome.LinkRequired;
            attempt.UserId = existingUser.Id;
            attempt.PendingProviderKey = identity.ProviderKey;
            attempt.PendingEmail = existingUser.Email;
            return null;
        }

        // Case 2: a new account with no password, linked to this identity.
        var newUser = new User
        {
            Email = email,
            Name = NameFor(identity, email),
            PasswordHash = null,
            Role = UserRole.User,
            CreatedAt = now,
            UpdatedAt = now
        };
        newUser.ExternalLogins.Add(new ExternalLogin
        {
            UserId = newUser.Id,
            Provider = ExternalLogin.MicrosoftProvider,
            ProviderKey = identity.ProviderKey,
            CreatedAt = now
        });
        _context.Users.Add(newUser);

        attempt.Outcome = MicrosoftSignInOutcome.SignIn;
        attempt.UserId = newUser.Id;
        return null;
    }

    // The result works once, for 10 minutes, fewer than 5 wrong passwords, and only in the browser that started the sign-in.
    private async Task<MicrosoftSignIn?> FindUsableResultAsync(string resultCode, string? browserBinding, DateTime now)
    {
        var resultCodeHash = TokenHash.Compute(resultCode);
        var attempt = await _context.MicrosoftSignIns.FirstOrDefaultAsync(signIn => signIn.ResultCodeHash == resultCodeHash);

        if (attempt is null
            || attempt.ResultUsedAt is not null
            || attempt.ResultExpiresAt is null
            || attempt.ResultExpiresAt <= now
            || attempt.FailedLinkAttempts >= MaxFailedLinkAttempts
            || !IsSameBrowser(attempt, browserBinding))
        {
            return null;
        }

        return attempt;
    }

    // Marks the result used. False when another request used it at the same moment.
    private async Task<bool> TryUseResultAsync(MicrosoftSignIn attempt, DateTime now)
    {
        attempt.ResultUsedAt = now;
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private bool IsRightPassword(User user, string password)
    {
        // Same care as the password sign-in: a too long password is never hashed,
        // and an account with no password is hashed anyway, so the time does not tell it apart.
        if (password.Length > User.PasswordMaxLength)
        {
            return false;
        }

        if (user.PasswordHash is null)
        {
            _passwordHasher.HashPassword(new User(), password);
            return false;
        }

        return _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    // Expired rows are removed when a new attempt is written, so the free database does not grow.
    // Saved on its own: when two starts run at once (a double click), both try to delete the same
    // rows, and the second delete finds nothing. That is fine, so the new attempt is still saved.
    private async Task RemoveExpiredAttemptsAsync(DateTime now)
    {
        var expired = await _context.MicrosoftSignIns
            .Where(signIn => signIn.ExpiresAt <= now && (signIn.ResultExpiresAt == null || signIn.ResultExpiresAt <= now))
            .ToListAsync();

        if (expired.Count == 0)
        {
            return;
        }

        _context.MicrosoftSignIns.RemoveRange(expired);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _context.ChangeTracker.Clear(); // Another request removed them first.
        }
    }

    // The name from Microsoft, cut to the limit; without one, the part of the email before the "@".
    private static string NameFor(MicrosoftIdentity identity, string email)
    {
        var name = identity.Name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            name = email[..email.IndexOf('@')];
        }

        return name.Length > User.NameMaxLength ? name[..User.NameMaxLength] : name;
    }

    // 32 random bytes in base64url: safe in a URL and impossible to guess.
    private static string CreateRandomValue()
    {
        return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
    }

    // A cookie value that this class could have made: 43 base64url characters.
    private static bool IsWellFormedRandomValue(string? value)
    {
        return value is { Length: 43 } && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
    }

    private static bool IsSameBrowser(MicrosoftSignIn attempt, string? browserBinding)
    {
        return !string.IsNullOrEmpty(browserBinding) && TokenHash.Compute(browserBinding) == attempt.BrowserBindingHash;
    }
}

// The Microsoft sign-in page, and the value the browser must keep in a cookie until the sign-in ends.
public sealed record MicrosoftSignInStart(Uri AuthorizeUrl, string BrowserBinding);

// The reasons in "#error=<reason>". The web app shows a message for each one.
public static class MicrosoftSignInErrors
{
    public const string Cancelled = "cancelled";
    public const string Unavailable = "unavailable";
    public const string EmailNotVerified = "email_not_verified";
    public const string Failed = "failed";
}

public sealed record MicrosoftExchangeResult(MicrosoftExchangeStatus Status, LoginResponse? Session, string? Email);

public enum MicrosoftExchangeStatus
{
    SignedIn,
    LinkRequired,
    Invalid,
    AlreadyLinked
}

public sealed record MicrosoftLinkResult(MicrosoftLinkStatus Status, LoginResponse? Session);

public enum MicrosoftLinkStatus
{
    SignedIn,
    InvalidCredentials,
    Invalid,
    AlreadyLinked
}
