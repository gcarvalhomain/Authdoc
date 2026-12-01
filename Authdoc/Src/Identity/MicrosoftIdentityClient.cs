using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Authdoc.Identity;

public sealed class MicrosoftIdentityClient : IMicrosoftIdentityClient
{
    private readonly HttpClient _httpClient;
    private readonly MicrosoftSignInOptions _options;
    private readonly MicrosoftIdTokenValidator _validator;
    private readonly ILogger<MicrosoftIdentityClient> _logger;

    public MicrosoftIdentityClient(
        HttpClient httpClient,
        IOptions<MicrosoftSignInOptions> options,
        MicrosoftIdTokenValidator validator,
        ILogger<MicrosoftIdentityClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _validator = validator;
        _logger = logger;
    }

    public Uri BuildAuthorizeUrl(string state, string nonce, string codeChallenge)
    {
        var url = QueryHelpers.AddQueryString(_options.AuthorizeEndpoint, new Dictionary<string, string?>
        {
            ["client_id"] = _options.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = _options.RedirectUri,
            ["response_mode"] = "query",
            ["scope"] = "openid profile email",
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["prompt"] = "select_account" // Lets the person pick another Microsoft account instead of the one already signed in.
        });

        return new Uri(url);
    }

    public async Task<MicrosoftIdentity?> RedeemCodeAsync(string code, string codeVerifier, string expectedNonce)
    {
        using var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = _options.ClientId!,
            ["client_secret"] = _options.ClientSecret!,
            ["code"] = code,
            ["redirect_uri"] = _options.RedirectUri!,
            ["code_verifier"] = codeVerifier // PKCE: proves that this server started the attempt.
        });

        try
        {
            using var response = await _httpClient.PostAsync(_options.TokenEndpoint, body);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

            if (!response.IsSuccessStatusCode)
            {
                // Only Microsoft's error code: the body is not logged, and the code and secret never are.
                var error = json.RootElement.TryGetProperty("error", out var errorCode) ? errorCode.GetString() : null;
                _logger.LogWarning("Microsoft refused the authorization code: {StatusCode} {Error}.", (int)response.StatusCode, error);
                return null;
            }

            if (!json.RootElement.TryGetProperty("id_token", out var idToken) || idToken.GetString() is not { } token)
            {
                _logger.LogWarning("Microsoft answered without an ID token.");
                return null;
            }

            return await _validator.ValidateAsync(token, expectedNonce);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogError(exception, "The call to the Microsoft token endpoint failed.");
            return null;
        }
    }
}
