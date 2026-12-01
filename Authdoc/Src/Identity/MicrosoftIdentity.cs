namespace Authdoc.Identity;

// Who signed in at Microsoft, read from a validated ID token.
// The person is TenantId + ObjectId; the email can change and is only used to find or create the account.
public sealed record MicrosoftIdentity(string TenantId, string ObjectId, string? Email, bool EmailVerified, string? Name)
{
    public string ProviderKey => $"{TenantId}:{ObjectId}";
}
