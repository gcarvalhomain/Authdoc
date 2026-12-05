using System.Net;
using System.Net.Http.Json;
using Authdoc.Application.DTOs;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

// GET /api/documents with search and sort.
public class DocumentSearchAndSortTests : IClassFixture<AuthdocApiFactory>
{
    private readonly AuthdocApiFactory _factory;

    public DocumentSearchAndSortTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ListDocuments_WithSearch_ReturnsOnlyMatchingDocuments()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("search-match@example.com");
        await client.CreateDocumentAsync("Old passport");
        await client.CreateDocumentAsync("Driver license");
        await client.CreateDocumentAsync("New Passport");

        // Act
        var response = await client.GetAsync("/api/documents?search=%20PASSPORT%20");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<DocumentResponse>>();
        Assert.Equal(2, page!.TotalCount);
        Assert.All(page.Items, item => Assert.Contains("passport", item.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ListDocuments_WithSearchOver100Characters_Returns400SearchTooLong()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("search-too-long@example.com");

        // Act
        var response = await client.GetAsync($"/api/documents?search={new string('a', 101)}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ApiErrors.SearchTooLong.Code, error!.Code);
    }

    [Fact]
    public async Task ListDocuments_WithSearchOf100Characters_Returns200()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("search-at-limit@example.com");

        // Act
        var response = await client.GetAsync($"/api/documents?search={new string('a', 100)}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
