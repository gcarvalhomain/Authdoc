using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Authdoc.Application.DTOs;
using Authdoc.Identity;
using Authdoc.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;

namespace Authdoc.Tests.Integration;

// The whole flow over HTTP, with the fake Microsoft of AuthdocApiFactory.
public class MicrosoftSignInEndpointsTests : IClassFixture<AuthdocApiFactory>
{
    private const string ResultPrefix = "/sign-in/microsoft#result=";

    private readonly AuthdocApiFactory _factory;
    private readonly HttpClient _client;

    public MicrosoftSignInEndpointsTests(AuthdocApiFactory factory)
    {
        _factory = factory;
        _client = CreateBrowser(factory);
    }

    // A browser: it keeps cookies, uses HTTPS (the sign-in cookie is Secure) and does not follow
    // redirects, because the redirects are the answer under test.
    private static HttpClient CreateBrowser(AuthdocApiFactory factory)
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
    }

    private static MicrosoftIdentity PersonalIdentity(string email, string objectId)
    {
        return new MicrosoftIdentity(MicrosoftIdTokenValidator.PersonalAccountsTenantId, objectId, email, EmailVerified: true, "Maria Silva");
    }

    // Start → Microsoft (fake) → callback. Returns where the callback sends the browser.
    private async Task<string> SignInAtMicrosoftAsync(MicrosoftIdentity identity)
    {
        var start = await _client.GetAsync("/api/auth/microsoft/start");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();

        _factory.MicrosoftClient.NextIdentity = identity;
        var callback = await _client.GetAsync($"/api/auth/microsoft/callback?code=authorization-code&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        return callback.Headers.Location!.OriginalString;
    }

    private static string ResultOf(string target)
    {
        Assert.StartsWith(ResultPrefix, target);
        return target[ResultPrefix.Length..];
    }

    [Fact]
    public async Task Start_Configured_RedirectsToMicrosoftWithState()
    {
        // Act
        var response = await _client.GetAsync("/api/auth/microsoft/start");

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("login.example", response.Headers.Location!.Host);
        Assert.False(string.IsNullOrEmpty(QueryHelpers.ParseQuery(response.Headers.Location.Query)["state"]));
    }

    [Fact]
    public async Task Start_Configured_SendsAnEncodedAddress()
    {
        // Act
        // Read on the server side: HttpClient encodes the Location header again when it parses it.
        var context = await _factory.Server.SendAsync(request =>
        {
            request.Request.Method = HttpMethods.Get;
            request.Request.Scheme = "https";
            request.Request.Path = "/api/auth/microsoft/start";
        });

        // Assert
        var location = context.Response.Headers.Location.ToString();
        Assert.DoesNotContain(" ", location);
        Assert.Contains("scope=openid%20profile%20email", location);
    }

    [Fact]
    public async Task Start_Configured_SetsTheBrowserCookie()
    {
        // Act
        var response = await _client.GetAsync("/api/auth/microsoft/start");

        // Assert
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("authdoc_microsoft_signin=", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth/microsoft", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Callback_FromAnotherBrowser_RedirectsToFailed()
    {
        // Arrange
        // Login CSRF: the attacker starts with their own Microsoft account and sends the callback link to a victim.
        var start = await _client.GetAsync("/api/auth/microsoft/start");
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        _factory.MicrosoftClient.NextIdentity = PersonalIdentity("csrf-callback@outlook.com", "csrf-object-1");
        var victim = CreateBrowser(_factory);

        // Act
        var response = await victim.GetAsync($"/api/auth/microsoft/callback?code=authorization-code&state={Uri.EscapeDataString(state)}");

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sign-in/microsoft#error=failed", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Exchange_FromAnotherBrowser_Returns400MicrosoftResultInvalid()
    {
        // Arrange
        // The attacker stops at "#result=..." and sends that link instead.
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("csrf-result@outlook.com", "csrf-object-2")));
        var victim = CreateBrowser(_factory);

        // Act
        var response = await victim.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("MICROSOFT_RESULT_INVALID", error!.Code);
    }

    [Fact]
    public async Task FullFlow_NewIdentity_ReturnsSession()
    {
        // Arrange
        var target = await SignInAtMicrosoftAsync(PersonalIdentity("endpoint-new@outlook.com", "endpoint-object-1"));

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result = ResultOf(target) });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.ReadSessionAsync();
        var signedIn = _factory.CreateClient();
        signedIn.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
        var me = await signedIn.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("endpoint-new@outlook.com", me.GetProperty("email").GetString());
        Assert.False(me.GetProperty("hasPassword").GetBoolean());
        Assert.True(me.GetProperty("microsoftConnected").GetBoolean());
    }

    [Fact]
    public async Task FullFlow_EmailOfPasswordAccount_Returns409ThenLinks()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        await adminClient.RegisterUserAsync("endpoint-link@outlook.com", "senha123");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("endpoint-link@outlook.com", "endpoint-object-2")));

        // Act
        var exchange = await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result });
        var link = await _client.PostAsJsonAsync("/api/auth/microsoft/link", new { result, password = "senha123" });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, exchange.StatusCode);
        var conflict = await exchange.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ACCOUNT_LINK_REQUIRED", conflict.GetProperty("code").GetString());
        Assert.Equal("endpoint-link@outlook.com", conflict.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.OK, link.StatusCode);
        var session = await link.ReadSessionAsync();
        Assert.True(session!.User.MicrosoftConnected);
        Assert.True(session.User.HasPassword);
        link.AssertRefreshCookie(session.RefreshToken);
    }

    [Fact]
    public async Task FullFlow_NewIdentity_SetsTheRefreshTokenCookie()
    {
        // Arrange
        var target = await SignInAtMicrosoftAsync(PersonalIdentity("endpoint-cookie@outlook.com", "endpoint-object-cookie"));

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result = ResultOf(target) });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.ReadSessionAsync();
        response.AssertRefreshCookie(session!.RefreshToken);
    }

    [Fact]
    public async Task FullFlow_NewIdentity_DoesNotReturnTheRefreshTokenInTheJson()
    {
        // Arrange
        var target = await SignInAtMicrosoftAsync(PersonalIdentity("endpoint-json@outlook.com", "endpoint-object-json"));

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result = ResultOf(target) });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await response.AssertNoRefreshTokenInJsonAsync();
    }

    [Fact]
    public async Task Callback_WorkAccountWithUnverifiedEmail_RedirectsToEmailNotVerified()
    {
        // Arrange
        // A work tenant that does not prove the email domain (no xms_edov).
        var identity = new MicrosoftIdentity("11111111-2222-3333-4444-555555555555", "endpoint-unverified", "someone@company.com", EmailVerified: false, "Someone");

        // Act
        var target = await SignInAtMicrosoftAsync(identity);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=email_not_verified", target);
    }

    [Fact]
    public async Task Callback_AccessDenied_RedirectsToCancelled()
    {
        // Arrange
        var start = await _client.GetAsync("/api/auth/microsoft/start");
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();

        // Act
        var response = await _client.GetAsync($"/api/auth/microsoft/callback?error=access_denied&state={Uri.EscapeDataString(state)}");

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sign-in/microsoft#error=cancelled", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Callback_WithoutParameters_RedirectsToFailed()
    {
        // Act
        var response = await _client.GetAsync("/api/auth/microsoft/callback");

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sign-in/microsoft#error=failed", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Exchange_AccountAlreadyHasMicrosoft_Returns409MicrosoftAlreadyLinked()
    {
        // Arrange
        var first = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("endpoint-two-microsoft@contoso.com", "endpoint-personal")));
        await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result = first });
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("endpoint-two-microsoft@contoso.com", "endpoint-other")));

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("MICROSOFT_ALREADY_LINKED", error!.Code);
    }

    [Fact]
    public async Task Callback_UnexpectedError_RedirectsToFailed()
    {
        // Arrange
        var start = await _client.GetAsync("/api/auth/microsoft/start");
        var state = QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        _factory.MicrosoftClient.NextRedeemException = new InvalidOperationException("Something broke");

        // Act
        var response = await _client.GetAsync($"/api/auth/microsoft/callback?code=authorization-code&state={Uri.EscapeDataString(state)}");

        // Assert
        // The person is sent back to the web app with a message, never to a raw error page.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sign-in/microsoft#error=failed", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Exchange_UnknownResult_Returns400MicrosoftResultInvalid()
    {
        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result = "a-result-nobody-made" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("MICROSOFT_RESULT_INVALID", error!.Code);
    }

    [Fact]
    public async Task Exchange_EmptyResult_Returns400InvalidRequest()
    {
        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/exchange", new { result = "" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("INVALID_REQUEST", error!.Code);
    }

    [Fact]
    public async Task Link_WrongPassword_Returns401InvalidCredentials()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        await adminClient.RegisterUserAsync("endpoint-wrong@outlook.com", "senha123");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("endpoint-wrong@outlook.com", "endpoint-object-3")));

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/link", new { result, password = "wrong-password" });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("INVALID_CREDENTIALS", error!.Code);
    }

    [Fact]
    public async Task Link_EmptyPassword_Returns400PasswordRequired()
    {
        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/microsoft/link", new { result = "some-result", password = "" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("PASSWORD_REQUIRED", error!.Code);
    }
}
