using System.Net;

namespace Authdoc.Tests.Integration;

// Every response, from the API or from the web app files, carries the security headers.
public class SecurityHeadersTests : IClassFixture<FrontendApiFactory>
{
    private readonly FrontendApiFactory _factory;

    public SecurityHeadersTests(FrontendApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetMe_WithoutToken_Returns401WithSecurityHeaders()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/users/me");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertSecurityHeaders(response);
    }

    [Fact]
    public async Task GetDocuments_WithToken_Returns200WithSecurityHeaders()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("security-headers-documents@example.com");

        // Act
        var response = await client.GetAsync("/api/documents");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertSecurityHeaders(response);
    }

    [Fact]
    public async Task Get_FrontendRoute_ReturnsIndexHtmlWithSecurityHeaders()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/documents");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertSecurityHeaders(response);
    }

    [Fact]
    public async Task Get_OverHttps_ReturnsStrictTransportSecurity()
    {
        // Arrange
        // HSTS is sent only over HTTPS and never to localhost, so the client uses another host.
        var client = _factory.CreateClient(new() { BaseAddress = new Uri("https://authdoc.test") });

        // Act
        var response = await client.GetAsync("/api/users/me");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("max-age=31536000", Header(response, "Strict-Transport-Security"));
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));
        Assert.Equal("frame-ancestors 'none'", Header(response, "Content-Security-Policy"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
}
