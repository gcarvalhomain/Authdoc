namespace Authdoc.Identity;

// The "Authentication:Microsoft" settings. Without the client id, the client secret and the
// redirect URI, Sign in with Microsoft is off and the API still starts.
public class MicrosoftSignInOptions
{
    public const string SectionName = "Authentication:Microsoft";

    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; } // A secret: User Secrets or an app setting, never appsettings.json.
    // From the settings, never from the request's Host header, so nobody can point the flow to another site.
    public string? RedirectUri { get; set; }
    // "common" lets both personal and work or school accounts sign in.
    public string Authority { get; set; } = "https://login.microsoftonline.com/common/v2.0";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId)
        && !string.IsNullOrWhiteSpace(ClientSecret)
        && !string.IsNullOrWhiteSpace(RedirectUri);

    // The OAuth endpoints live next to the authority: ".../common/v2.0" → ".../common/oauth2/v2.0/...".
    public string AuthorizeEndpoint => $"{TenantUrl}/oauth2/v2.0/authorize";
    public string TokenEndpoint => $"{TenantUrl}/oauth2/v2.0/token";
    public string MetadataAddress => $"{Authority.TrimEnd('/')}/.well-known/openid-configuration";

    private string TenantUrl
    {
        get
        {
            var authority = Authority.TrimEnd('/');
            return authority.EndsWith("/v2.0", StringComparison.Ordinal) ? authority[..^"/v2.0".Length] : authority;
        }
    }
}
