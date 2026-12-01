using Authdoc.Identity;

namespace Authdoc.Tests;

// A Microsoft for the tests: no internet, and the test chooses who "signed in".
public sealed class FakeMicrosoftIdentityClient : IMicrosoftIdentityClient
{
    // The identity that the next code redeem returns. Null acts like Microsoft refusing the code.
    public MicrosoftIdentity? NextIdentity { get; set; }

    // When set, the next redeem throws it, like a broken network or database.
    public Exception? NextRedeemException { get; set; }

    public string? LastCodeVerifier { get; private set; }
    public string? LastNonce { get; private set; }
    public string? LastCodeChallenge { get; private set; }

    public Uri BuildAuthorizeUrl(string state, string nonce, string codeChallenge)
    {
        LastCodeChallenge = codeChallenge;
        // With a scope that has spaces, like the real one.
        return new Uri($"https://login.example/authorize?scope=openid%20profile%20email&state={Uri.EscapeDataString(state)}&nonce={Uri.EscapeDataString(nonce)}");
    }

    public Task<MicrosoftIdentity?> RedeemCodeAsync(string code, string codeVerifier, string expectedNonce)
    {
        LastCodeVerifier = codeVerifier;
        LastNonce = expectedNonce;
        if (NextRedeemException is { } exception)
        {
            NextRedeemException = null;
            throw exception;
        }

        return Task.FromResult(NextIdentity);
    }
}
