namespace Authdoc.Models.Entities;

// One "Sign in with Microsoft" attempt. It lives 10 minutes and works once.
// First it holds what the callback checks (state, nonce, PKCE verifier); after the callback,
// it holds the one-time result that the web app trades for a session.
public class MicrosoftSignIn
{
    public const int HashLength = 64; // Hex of a SHA-256.
    public const int RandomValueMaxLength = 64; // Base64url of 32 random bytes is 43 characters.

    public Guid Id { get; set; } = Guid.NewGuid();
    public string StateHash { get; set; } = string.Empty;
    // Hash of the random cookie given to the browser that started the attempt. The callback, the
    // exchange and the link work only in that browser, so a link sent by someone else does nothing (login CSRF).
    public string BrowserBindingHash { get; set; } = string.Empty;
    public string Nonce { get; set; } = string.Empty;
    // Kept as it is, because the server sends it to Microsoft. It is never sent to the browser.
    public string CodeVerifier { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    // Set when the callback uses the attempt, so the same callback URL cannot be used twice.
    public DateTime? UsedAt { get; set; }

    public string? ResultCodeHash { get; set; }
    public DateTime? ResultExpiresAt { get; set; }
    // Set when the web app trades the result for a session, so the result works once.
    public DateTime? ResultUsedAt { get; set; }
    public MicrosoftSignInOutcome? Outcome { get; set; }
    // SignIn: the user to sign in. LinkRequired: the existing account that must prove its password.
    public Guid? UserId { get; set; }
    // LinkRequired only: the Microsoft identity ("{tid}:{oid}") and the email to show on the password step.
    public string? PendingProviderKey { get; set; }
    public string? PendingEmail { get; set; }
    public int FailedLinkAttempts { get; set; }
}

public enum MicrosoftSignInOutcome
{
    SignIn = 1,
    LinkRequired = 2
}
