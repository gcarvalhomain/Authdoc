using System.Net;
using System.Net.Http.Headers;

namespace Authdoc.Tests.Integration;

// The web app files are compressed. API responses are not: they can carry tokens and
// personal data, and compressing secrets over HTTPS opens the door to the BREACH attack.
public class ResponseCompressionTests : IClassFixture<FrontendApiFactory>
{
    private readonly FrontendApiFactory _factory;

    public ResponseCompressionTests(FrontendApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Get_HashedAssetOverHttps_ReturnsBrotliCompressedFile()
    {
        // Arrange
        var client = CreateHttpsClientThatAcceptsCompression();

        // Act
        var response = await client.GetAsync(FrontendApiFactory.AssetPath);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["br"], response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task Get_FrontendRouteOverHttps_ReturnsBrotliCompressedIndexHtml()
    {
        // Arrange
        var client = CreateHttpsClientThatAcceptsCompression();

        // Act
        var response = await client.GetAsync("/documents");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["br"], response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task Login_OverHttps_ReturnsUncompressedTokens()
    {
        // Arrange
        var client = CreateHttpsClientThatAcceptsCompression();

        // Act
        var response = await client.PostAsync("/api/auth/login", JsonContent(
            $$"""{"email":"{{AuthdocApiFactory.AdminEmail}}","password":"{{AuthdocApiFactory.AdminPassword}}"}"""));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task GetDocuments_OverHttps_ReturnsUncompressedList()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("compression-documents@example.com");
        var httpsClient = CreateHttpsClientThatAcceptsCompression();
        httpsClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        // Act
        var response = await httpsClient.GetAsync("/api/documents");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(response.Content.Headers.ContentEncoding);
    }

    private HttpClient CreateHttpsClientThatAcceptsCompression()
    {
        var client = _factory.CreateClient(new() { BaseAddress = new Uri("https://authdoc.test") });
        client.DefaultRequestHeaders.AcceptEncoding.Add(new StringWithQualityHeaderValue("br"));
        client.DefaultRequestHeaders.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        return client;
    }

    private static StringContent JsonContent(string json) =>
        new(json, System.Text.Encoding.UTF8, "application/json");
}
