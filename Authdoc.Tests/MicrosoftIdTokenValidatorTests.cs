using System.Security.Cryptography;
using Authdoc.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Authdoc.Tests;

// The tests make their own key and their own "Microsoft" metadata, so they need no internet.
public class MicrosoftIdTokenValidatorTests
{
    private const string ClientId = "test-client-id";
    private const string Nonce = "test-nonce";
    private const string WorkTenantId = "11111111-2222-3333-4444-555555555555";
    private const string ObjectId = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";

    private static readonly RsaSecurityKey MicrosoftKey = new(RSA.Create(2048)) { KeyId = "microsoft-key" };
    private static readonly RsaSecurityKey UnknownKey = new(RSA.Create(2048)) { KeyId = "unknown-key" };

    private static MicrosoftIdTokenValidator CreateValidator()
    {
        var configuration = new OpenIdConnectConfiguration();
        configuration.SigningKeys.Add(MicrosoftKey);
        var metadata = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        var options = Options.Create(new MicrosoftSignInOptions
        {
            ClientId = ClientId,
            ClientSecret = "test-secret",
            RedirectUri = "http://localhost/api/auth/microsoft/callback"
        });

        return new MicrosoftIdTokenValidator(metadata, options, NullLogger<MicrosoftIdTokenValidator>.Instance);
    }

    private static string IssuerOf(string tenantId) => $"https://login.microsoftonline.com/{tenantId}/v2.0";

    // A token like the one Microsoft sends. Each test changes only what it checks.
    private static string CreateToken(
        string tenantId,
        string? issuer = null,
        string audience = ClientId,
        string nonce = Nonce,
        DateTime? expires = null,
        SecurityKey? key = null,
        Dictionary<string, object>? extraClaims = null)
    {
        var now = DateTime.UtcNow;
        var expiresAt = expires ?? now.AddHours(1);
        var claims = new Dictionary<string, object>
        {
            ["tid"] = tenantId,
            ["oid"] = ObjectId,
            ["nonce"] = nonce,
            ["name"] = "Maria Silva",
            ["email"] = "maria@example.com"
        };
        foreach (var claim in extraClaims ?? new Dictionary<string, object>())
        {
            claims[claim.Key] = claim.Value;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer ?? IssuerOf(tenantId),
            Audience = audience,
            IssuedAt = expiresAt.AddHours(-1),
            NotBefore = expiresAt.AddHours(-1),
            Expires = expiresAt,
            Claims = claims,
            SigningCredentials = new SigningCredentials(key ?? MicrosoftKey, SecurityAlgorithms.RsaSha256)
        });
    }

    [Fact]
    public async Task ValidateAsync_PersonalAccount_ReturnsVerifiedEmail()
    {
        // Arrange
        var token = CreateToken(MicrosoftIdTokenValidator.PersonalAccountsTenantId);

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.NotNull(identity);
        Assert.Equal(MicrosoftIdTokenValidator.PersonalAccountsTenantId, identity.TenantId);
        Assert.Equal(ObjectId, identity.ObjectId);
        Assert.Equal("maria@example.com", identity.Email);
        Assert.True(identity.EmailVerified);
        Assert.Equal("Maria Silva", identity.Name);
        Assert.Equal($"{MicrosoftIdTokenValidator.PersonalAccountsTenantId}:{ObjectId}", identity.ProviderKey);
    }

    [Fact]
    public async Task ValidateAsync_PersonalAccountWithoutEmailClaim_UsesPreferredUsername()
    {
        // Arrange
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = IssuerOf(MicrosoftIdTokenValidator.PersonalAccountsTenantId),
            Audience = ClientId,
            Expires = DateTime.UtcNow.AddHours(1),
            Claims = new Dictionary<string, object>
            {
                ["tid"] = MicrosoftIdTokenValidator.PersonalAccountsTenantId,
                ["oid"] = ObjectId,
                ["nonce"] = Nonce,
                ["preferred_username"] = "maria@outlook.com"
            },
            SigningCredentials = new SigningCredentials(MicrosoftKey, SecurityAlgorithms.RsaSha256)
        });

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.Equal("maria@outlook.com", identity!.Email);
        Assert.True(identity.EmailVerified);
    }

    [Fact]
    public async Task ValidateAsync_WorkAccountWithXmsEdovTrue_ReturnsVerifiedEmail()
    {
        // Arrange
        var token = CreateToken(WorkTenantId, extraClaims: new Dictionary<string, object> { ["xms_edov"] = true });

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.NotNull(identity);
        Assert.True(identity.EmailVerified);
    }

    [Fact]
    public async Task ValidateAsync_WorkAccountWithXmsEdovAsText_ReturnsVerifiedEmail()
    {
        // Arrange
        var token = CreateToken(WorkTenantId, extraClaims: new Dictionary<string, object> { ["xms_edov"] = "1" });

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.True(identity!.EmailVerified);
    }

    [Fact]
    public async Task ValidateAsync_WorkAccountWithoutXmsEdov_ReturnsUnverifiedEmail()
    {
        // Arrange
        var token = CreateToken(WorkTenantId);

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.NotNull(identity);
        Assert.False(identity.EmailVerified);
    }

    [Fact]
    public async Task ValidateAsync_WrongAudience_ReturnsNull()
    {
        // Arrange
        var token = CreateToken(MicrosoftIdTokenValidator.PersonalAccountsTenantId, audience: "another-app");

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.Null(identity);
    }

    [Fact]
    public async Task ValidateAsync_IssuerOfAnotherTenant_ReturnsNull()
    {
        // Arrange
        // The token says it is of the work tenant, but another tenant issued it.
        var token = CreateToken(WorkTenantId, issuer: IssuerOf("99999999-9999-9999-9999-999999999999"));

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.Null(identity);
    }

    [Fact]
    public async Task ValidateAsync_Expired_ReturnsNull()
    {
        // Arrange
        var token = CreateToken(MicrosoftIdTokenValidator.PersonalAccountsTenantId, expires: DateTime.UtcNow.AddHours(-1));

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.Null(identity);
    }

    [Fact]
    public async Task ValidateAsync_WrongNonce_ReturnsNull()
    {
        // Arrange
        var token = CreateToken(MicrosoftIdTokenValidator.PersonalAccountsTenantId, nonce: "nonce-of-another-attempt");

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.Null(identity);
    }

    [Fact]
    public async Task ValidateAsync_SignedWithUnknownKey_ReturnsNull()
    {
        // Arrange
        var token = CreateToken(MicrosoftIdTokenValidator.PersonalAccountsTenantId, key: UnknownKey);

        // Act
        var identity = await CreateValidator().ValidateAsync(token, Nonce);

        // Assert
        Assert.Null(identity);
    }

    [Fact]
    public async Task ValidateAsync_NotAToken_ReturnsNull()
    {
        // Act
        var identity = await CreateValidator().ValidateAsync("not-a-token", Nonce);

        // Assert
        Assert.Null(identity);
    }
}
