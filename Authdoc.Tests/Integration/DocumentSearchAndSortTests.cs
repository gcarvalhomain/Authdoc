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
    public async Task ListDocuments_WithSortNameInUpperCase_ReturnsAToZ()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("sort-name@example.com");
        await client.CreateDocumentAsync("Visa");
        await client.CreateDocumentAsync("Driver license");
        await client.CreateDocumentAsync("Passport");

        // Act
        var response = await client.GetAsync("/api/documents?sort=NAME");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<DocumentResponse>>();
        Assert.Equal(["Driver license", "Passport", "Visa"], page!.Items.Select(item => item.Name));
    }

    [Fact]
    public async Task ListDocuments_WithSearchAndSort_ReturnsMatchingDocumentsInThatOrder()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("search-and-sort@example.com");
        await client.CreateDocumentAsync("Passport B");
        await client.CreateDocumentAsync("Visa");
        await client.CreateDocumentAsync("Passport A");

        // Act
        var response = await client.GetAsync("/api/documents?search=passport&sort=name");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<DocumentResponse>>();
        Assert.Equal(["Passport A", "Passport B"], page!.Items.Select(item => item.Name));
    }

    [Theory]
    [InlineData("size")]
    [InlineData("1")]
    [InlineData("name desc")]
    public async Task ListDocuments_WithInvalidSort_Returns400SortInvalid(string sort)
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync($"sort-invalid-{Guid.NewGuid()}@example.com");

        // Act
        var response = await client.GetAsync($"/api/documents?sort={Uri.EscapeDataString(sort)}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ApiErrors.SortInvalid.Code, error!.Code);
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
