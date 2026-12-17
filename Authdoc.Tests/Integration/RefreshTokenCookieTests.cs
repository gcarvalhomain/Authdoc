using System.Net;
using System.Net.Http.Json;
using Authdoc.Application.DTOs;
using Authdoc.Responses;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Authdoc.Tests.Integration;

// The refresh token travels only in an HttpOnly cookie, so JavaScript (and an XSS bug) can never read it.
// The JSON answers do not have it.
public class RefreshTokenCookieTests : IClassFixture<AuthdocApiFactory>
{
    private const string Password = "Test-Cookie-Password-123";

    private readonly AuthdocApiFactory _factory;

    public RefreshTokenCookieTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    // A browser: it keeps cookies and uses HTTPS, because the cookie is Secure.
    private HttpClient CreateBrowser()
    {
        return _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });
    }

    private async Task<(HttpClient Browser, LoginResponse Login)> SignInAsync(string email)
    {
        var adminClient = await _factory.CreateAdminClientAsync();
        await adminClient.RegisterUserAsync(email, Password);

        var browser = CreateBrowser();
        var response = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        return (browser, await response.ReadSessionAsync());
    }

    [Fact]
    public async Task Login_WithValidCredentials_SetsTheRefreshTokenCookie()
    {
        // Arrange
        var email = "cookie-login@example.com";
        var adminClient = await _factory.CreateAdminClientAsync();
        await adminClient.RegisterUserAsync(email, Password);
        var browser = CreateBrowser();

        // Act
        var response = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.ReadSessionAsync();
        response.AssertRefreshCookie(login!.RefreshToken);
    }

    [Fact]
    public async Task Login_WithValidCredentials_DoesNotReturnTheRefreshTokenInTheJson()
    {
        // Arrange
        var email = "cookie-login-json@example.com";
        var adminClient = await _factory.CreateAdminClientAsync();
        await adminClient.RegisterUserAsync(email, Password);
        var browser = CreateBrowser();

        // Act
        var response = await browser.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await response.AssertNoRefreshTokenInJsonAsync();
    }

    [Fact]
    public async Task Login_WithWrongPassword_DoesNotSetTheCookie()
    {
        // Arrange
        var browser = CreateBrowser();

        // Act
        var response = await browser.PostAsJsonAsync("/api/auth/login",
            new { email = AuthdocApiFactory.AdminEmail, password = "wrong-password" });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.RefreshCookieHeader());
    }

    [Fact]
    public async Task Refresh_WithOnlyTheCookie_Returns200AndRotatesTheCookie()
    {
        // Arrange
        var (browser, login) = await SignInAsync("cookie-refresh@example.com");

        // Act
        var response = await browser.PostAsync("/api/auth/refresh", null);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var renewed = await response.ReadSessionAsync();
        Assert.NotEqual(login.RefreshToken, renewed!.RefreshToken);
        response.AssertRefreshCookie(renewed.RefreshToken);
    }

    [Fact]
    public async Task Refresh_WithOnlyTheCookie_DoesNotReturnTheRefreshTokenInTheJson()
    {
        // Arrange
        var (browser, _) = await SignInAsync("cookie-refresh-json@example.com");

        // Act
        var response = await browser.PostAsync("/api/auth/refresh", null);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await response.AssertNoRefreshTokenInJsonAsync();
    }

    [Fact]
    public async Task Refresh_WithCookieAndEmptyJsonBody_Returns200()
    {
        // Arrange
        var (browser, _) = await SignInAsync("cookie-refresh-empty-body@example.com");

        // Act
        var response = await browser.PostAsJsonAsync("/api/auth/refresh", new { });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithCookieAndATokenInTheBody_IgnoresTheBody()
    {
        // Arrange
        // Only the cookie counts; a token in the body is never read.
        var (browser, _) = await SignInAsync("cookie-refresh-wins@example.com");

        // Act
        var response = await browser.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "an-unknown-token" });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithOnlyTheBody_Returns400RefreshTokenRequired()
    {
        // Arrange
        // A valid token in the body is not enough: it must come in the HttpOnly cookie.
        var (_, login) = await SignInAsync("cookie-refresh-body-only@example.com");
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = login.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ApiErrors.RefreshTokenRequired.Code, error!.Code);
    }

    [Fact]
    public async Task Refresh_WithoutCookieAndWithoutBody_Returns400RefreshTokenRequired()
    {
        // Arrange
        var browser = CreateBrowser();

        // Act
        var response = await browser.PostAsync("/api/auth/refresh", null);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ApiErrors.RefreshTokenRequired.Code, error!.Code);
    }

    [Fact]
    public async Task Refresh_WithCookieAndUnreadableBody_Returns200()
    {
        // Arrange
        // The body is never read, so even broken JSON does not matter.
        var (browser, _) = await SignInAsync("cookie-refresh-bad-body@example.com");

        // Act
        var response = await browser.PostAsync("/api/auth/refresh",
            new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithADeadTokenInTheCookie_Returns401AndDeletesTheCookie()
    {
        // Arrange
        var (browser, _) = await SignInAsync("cookie-refresh-dead@example.com");
        await browser.PostAsync("/api/auth/logout", new StringContent(""));
        browser.DefaultRequestHeaders.Add("Cookie", "authdoc_refresh=a-dead-token");

        // Act
        var response = await browser.PostAsync("/api/auth/refresh", null);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var deleted = response.RefreshCookieHeader();
        Assert.NotNull(deleted);
        Assert.Contains("expires=Thu, 01 Jan 1970", deleted);
    }

    [Fact]
    public async Task ChangePassword_WithValidRequest_DeletesTheCookie()
    {
        // Arrange
        var (browser, login) = await SignInAsync("cookie-password@example.com");
        browser.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login.Token);

        // Act
        var response = await browser.PutAsJsonAsync("/api/auth/password", new
        {
            currentPassword = Password,
            newPassword = "Another-Cookie-Password-456",
            confirmationPassword = "Another-Cookie-Password-456"
        });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var deleted = response.RefreshCookieHeader();
        Assert.NotNull(deleted);
        Assert.Contains("expires=Thu, 01 Jan 1970", deleted);
    }

    [Fact]
    public async Task Logout_WithOnlyTheCookie_RevokesTheTokenAndDeletesTheCookie()
    {
        // Arrange
        var (browser, login) = await SignInAsync("cookie-logout@example.com");

        // Act
        var response = await browser.PostAsync("/api/auth/logout", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var deleted = response.RefreshCookieHeader();
        Assert.NotNull(deleted);
        Assert.Contains("expires=Thu, 01 Jan 1970", deleted);
        var client = _factory.CreateClient();
        var refresh = await client.PostWithRefreshCookieAsync("/api/auth/refresh", login.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Logout_WithUnknownToken_Returns204AndDeletesTheCookie()
    {
        // Arrange
        var browser = CreateBrowser();

        // Act
        var response = await browser.PostWithRefreshCookieAsync("/api/auth/logout", "unknown-token");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(response.RefreshCookieHeader());
    }

    [Fact]
    public async Task Logout_WithOnlyTheBody_Returns400RefreshTokenRequiredAndKeepsTheSession()
    {
        // Arrange
        var (_, login) = await SignInAsync("cookie-logout-body-only@example.com");
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = login.RefreshToken });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ApiErrors.RefreshTokenRequired.Code, error!.Code);
        var refresh = await client.PostWithRefreshCookieAsync("/api/auth/refresh", login.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }
}
