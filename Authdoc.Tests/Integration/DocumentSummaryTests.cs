using System.Net;
using System.Net.Http.Json;
using Authdoc.Application.DTOs;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

// GET /api/documents/summary and the status filter of GET /api/documents
// (docs/contracts/document-expiry-notifications.md, part B4).
public class DocumentSummaryTests : IClassFixture<AuthdocApiFactory>
{
    private readonly AuthdocApiFactory _factory;

    public DocumentSummaryTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    // The API uses today's date in UTC, so the tests do too.
    private static string DaysFromToday(int days)
    {
        return DateOnly.FromDateTime(DateTime.UtcNow).AddDays(days).ToString("yyyy-MM-dd");
    }

    private static async Task CreateDocumentAsync(HttpClient client, string name, string? expiresAt)
    {
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            country = "BR",
            type = "PASSPORT",
            name,
            number = "FZ123456",
            issuedAt = "2020-01-10",
            expiresAt
        });
        response.EnsureSuccessStatusCode();
    }

    // An expired document, one that expires soon and one that is valid.
    private static async Task CreateOneOfEachStatusAsync(HttpClient client)
    {
        await CreateDocumentAsync(client, "Expired", DaysFromToday(-3));
        await CreateDocumentAsync(client, "Expiring soon", DaysFromToday(10));
        await CreateDocumentAsync(client, "Valid", null);
    }

    [Fact]
    public async Task GetSummary_WithDocuments_ReturnsCountsAndNeedsAttention()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("summary-counts@gmail.com");
        await CreateOneOfEachStatusAsync(client);

        // Act
        var response = await client.GetAsync("/api/documents/summary");

        // Assert
        // A 200 also proves that "summary" is not read as the id of /api/documents/{id}.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.Content.ReadFromJsonAsync<DocumentSummaryResponse>();
        Assert.Equal(3, summary!.Total);
        Assert.Equal(1, summary.Valid);
        Assert.Equal(1, summary.ExpiringSoon);
        Assert.Equal(1, summary.Expired);
        Assert.Equal(["Expired", "Expiring soon"], summary.NeedsAttention.Select(item => item.Name));
        Assert.Equal([-3, 10], summary.NeedsAttention.Select(item => item.DaysLeft));
    }

    [Fact]
    public async Task GetSummary_WithDocumentsOfAnotherUser_CountsOnlyOwnDocuments()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("summary-own@gmail.com");
        var (otherClient, _) = await _factory.CreateUserClientAsync("summary-other@gmail.com");
        await CreateDocumentAsync(client, "Mine", DaysFromToday(5));
        await CreateDocumentAsync(otherClient, "Not mine", DaysFromToday(-5));

        // Act
        var summary = await client.GetFromJsonAsync<DocumentSummaryResponse>("/api/documents/summary");

        // Assert
        Assert.Equal(1, summary!.Total);
        Assert.Equal(0, summary.Expired);
        Assert.Equal("Mine", Assert.Single(summary.NeedsAttention).Name);
    }

    [Fact]
    public async Task GetSummary_WithoutDocuments_ReturnsZeros()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("summary-empty@gmail.com");

        // Act
        var summary = await client.GetFromJsonAsync<DocumentSummaryResponse>("/api/documents/summary");

        // Assert
        Assert.Equal(0, summary!.Total);
        Assert.Empty(summary.NeedsAttention);
    }

    [Fact]
    public async Task GetSummary_WithoutToken_Returns401Unauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/documents/summary");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ListDocuments_WithStatusExpiredAndExpiringSoon_ReturnsOnlyThoseEarliestFirst()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("status-filter-two@gmail.com");
        await CreateOneOfEachStatusAsync(client);

        // Act
        var response = await client.GetAsync("/api/documents?status=ExpiringSoon&status=Expired");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResponse<DocumentResponse>>();
        Assert.Equal(2, page!.TotalCount);
        Assert.Equal(["Expired", "Expiring soon"], page.Items.Select(item => item.Name));
    }

    [Fact]
    public async Task ListDocuments_WithLowercaseStatus_FiltersByStatus()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("status-filter-case@gmail.com");
        await CreateOneOfEachStatusAsync(client);

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<DocumentResponse>>("/api/documents?status=expired");

        // Assert
        Assert.Equal("Expired", Assert.Single(page!.Items).Name);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1")]
    [InlineData("")]
    public async Task ListDocuments_WithInvalidStatus_Returns400StatusInvalid(string status)
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync($"status-invalid-{Guid.NewGuid():N}@gmail.com");

        // Act
        var response = await client.GetAsync($"/api/documents?status={status}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(ApiErrors.StatusInvalid.Code, error!.Code);
    }
}
