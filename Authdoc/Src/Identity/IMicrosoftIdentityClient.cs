namespace Authdoc.Identity;

// Every call to Microsoft goes through here, so the tests can use a fake Microsoft.
public interface IMicrosoftIdentityClient
{
    // The Microsoft sign-in page for this attempt.
    Uri BuildAuthorizeUrl(string state, string nonce, string codeChallenge);

    // Trades the code from the callback for an ID token (server to server) and validates it.
    // Returns null when Microsoft refuses the code or the token is not valid.
    Task<MicrosoftIdentity?> RedeemCodeAsync(string code, string codeVerifier, string expectedNonce);
}
