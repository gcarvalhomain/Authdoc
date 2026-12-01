using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Authdoc.Identity;

// Checks the ID token that Microsoft sends after the sign-in. It comes server to server over
// HTTPS, but it is checked anyway: signature, audience, issuer, lifetime and nonce.
public sealed class MicrosoftIdTokenValidator
{
    // The tenant of every personal Microsoft account (Outlook, Hotmail, Live).
    public const string PersonalAccountsTenantId = "9188040d-6c67-4c5b-b112-36a304b66dad";

    private readonly IConfigurationManager<OpenIdConnectConfiguration> _metadata;
    private readonly MicrosoftSignInOptions _options;
    private readonly ILogger<MicrosoftIdTokenValidator> _logger;
    private readonly JsonWebTokenHandler _handler = new();

    public MicrosoftIdTokenValidator(
        IConfigurationManager<OpenIdConnectConfiguration> metadata,
        IOptions<MicrosoftSignInOptions> options,
        ILogger<MicrosoftIdTokenValidator> logger)
    {
        _metadata = metadata; // Microsoft's signing keys, downloaded once and cached.
        _options = options.Value;
        _logger = logger;
    }

    // Returns null when the token cannot be trusted. The log gets the reason, never the token.
    public async Task<MicrosoftIdentity?> ValidateAsync(string idToken, string expectedNonce)
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId))
        {
            _logger.LogWarning("Microsoft ID token refused: the client id is not configured.");
            return null;
        }

        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await _metadata.GetConfigurationAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Microsoft ID token refused: the Microsoft signing keys could not be read.");
            return null;
        }

        var parameters = new TokenValidationParameters
        {
            ValidateAudience = true,
            ValidAudience = _options.ClientId, // The token was made for this app, not for another one.
            ValidateIssuer = true,
            IssuerValidator = ValidateIssuerOfTokenTenant,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = configuration.SigningKeys,
            RequireSignedTokens = true
        };

        var result = await _handler.ValidateTokenAsync(idToken, parameters);
        if (!result.IsValid)
        {
            // Only the kind of failure: its message could carry parts of the token.
            _logger.LogWarning("Microsoft ID token refused: {Reason}.", result.Exception?.GetType().Name ?? "invalid");
            return null;
        }

        var claims = result.Claims;

        // The nonce ties the token to this sign-in attempt, so an old token cannot be used again.
        if (ReadString(claims, "nonce") != expectedNonce)
        {
            _logger.LogWarning("Microsoft ID token refused: the nonce does not match the sign-in attempt.");
            return null;
        }

        var tenantId = ReadString(claims, "tid");
        var objectId = ReadString(claims, "oid");
        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(objectId))
        {
            _logger.LogWarning("Microsoft ID token refused: it has no tid or oid.");
            return null;
        }

        var isPersonalAccount = tenantId == PersonalAccountsTenantId;
        var email = ReadEmail(claims, isPersonalAccount);

        // A personal account's email is Microsoft's own. A work or school email counts only when
        // xms_edov says that its domain belongs to the tenant; otherwise anyone could create a
        // tenant, type another person's email and take their account ("nOAuth").
        var emailVerified = email is not null && (isPersonalAccount || ReadBool(claims, "xms_edov"));

        return new MicrosoftIdentity(tenantId, objectId, email, emailVerified, ReadString(claims, "name"));
    }

    // With the "common" authority every tenant has its own issuer, so it is checked against the token's own tid.
    private static string ValidateIssuerOfTokenTenant(string issuer, SecurityToken token, TokenValidationParameters parameters)
    {
        if (token is JsonWebToken jsonWebToken
            && jsonWebToken.TryGetPayloadValue<string>("tid", out var tenantId)
            && !string.IsNullOrWhiteSpace(tenantId)
            && issuer == $"https://login.microsoftonline.com/{tenantId}/v2.0")
        {
            return issuer;
        }

        throw new SecurityTokenInvalidIssuerException("The issuer does not match the tenant of the token.");
    }

    private static string? ReadEmail(IDictionary<string, object> claims, bool isPersonalAccount)
    {
        var email = ReadString(claims, "email");
        if (!string.IsNullOrWhiteSpace(email))
        {
            return email.Trim();
        }

        // A personal account may have no email claim; its sign-in name is then its Microsoft email.
        // For a work account the sign-in name is not a proven email, so it is not used.
        var preferredUsername = ReadString(claims, "preferred_username");
        if (isPersonalAccount && preferredUsername is not null && preferredUsername.Contains('@'))
        {
            return preferredUsername.Trim();
        }

        return null;
    }

    private static string? ReadString(IDictionary<string, object> claims, string name)
    {
        return claims.TryGetValue(name, out var value) ? value?.ToString() : null;
    }

    // xms_edov may come as a JSON true or as the text "1" / "true".
    private static bool ReadBool(IDictionary<string, object> claims, string name)
    {
        if (!claims.TryGetValue(name, out var value))
        {
            return false;
        }

        return value switch
        {
            bool flag => flag,
            int number => number == 1,
            long number => number == 1,
            string text => text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
