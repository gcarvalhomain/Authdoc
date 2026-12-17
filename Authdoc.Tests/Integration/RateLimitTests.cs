using System.Net;
using System.Net.Http.Json;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

public class RateLimitTests : IClassFixture<RateLimitedApiFactory>
{
    private readonly RateLimitedApiFactory _factory;

    public RateLimitTests(RateLimitedApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Login_AfterFiveAttempts_Returns429TooManyRequests()
    {
        // Arrange
        var client = _factory.CreateClient();
        var wrongLogin = new { email = AuthdocApiFactory.AdminEmail, password = "wrong-password" };

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var allowed = await client.PostAsJsonAsync("/api/auth/login", wrongLogin);
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", wrongLogin);

        // Assert
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("TOO_MANY_REQUESTS", error!.Code);
    }

    [Fact]
    public async Task Register_AfterFiveAttempts_Returns429TooManyRequests()
    {
        // Arrange
        var client = _factory.CreateClient();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var allowed = await client.PostAsJsonAsync("/api/auth/register", NewAccount($"ratelimit{attempt}@gmail.com"));
            Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
        }

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/register", NewAccount("ratelimit6@gmail.com"));

        // Assert
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("TOO_MANY_REQUESTS", error!.Code);
    }

    private static object NewAccount(string email)
    {
        return new
        {
            name = "Rate Limit",
            email,
            password = "senha123",
            confirmationPassword = "senha123"
        };
    }

    [Fact]
    public async Task Refresh_AfterFiveAttempts_Returns429TooManyRequests()
    {
        // Arrange
        var client = _factory.CreateClient();
        const string invalidRefresh = "invalid-token";

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var allowed = await client.PostWithRefreshCookieAsync("/api/auth/refresh", invalidRefresh);
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        // Act
        var response = await client.PostWithRefreshCookieAsync("/api/auth/refresh", invalidRefresh);

        // Assert
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("TOO_MANY_REQUESTS", error!.Code);
    }
}
