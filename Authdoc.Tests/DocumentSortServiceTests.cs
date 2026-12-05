using Authdoc.Application.Services;
using Authdoc.Data;
using Authdoc.Models;
using Authdoc.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Authdoc.Tests;

// The sort of DocumentService.ListAsync.
public class DocumentSortServiceTests
{
    private static readonly DateOnly Today = new(2026, 6, 1);

    private static ManagerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ManagerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ManagerDbContext(options);
    }

    // Three documents of one owner: Visa (oldest, expires last), Passport (expired, newest)
    // and Driver license (no expiry date, in the middle).
    private static async Task<(DocumentService Service, Guid OwnerId)> CreateServiceWithThreeDocumentsAsync(ManagerDbContext context)
    {
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(
            NewDocument(ownerId, "Visa", createdAt: new DateTime(2026, 1, 1), expiresAt: Today.AddYears(3)),
            NewDocument(ownerId, "Passport", createdAt: new DateTime(2026, 3, 1), expiresAt: Today.AddDays(-10)),
            NewDocument(ownerId, "Driver license", createdAt: new DateTime(2026, 2, 1), expiresAt: null));
        await context.SaveChangesAsync();
        return (new DocumentService(context, new InMemoryFileStorage()), ownerId);
    }

    private static Document NewDocument(Guid ownerId, string name, DateTime createdAt, DateOnly? expiresAt)
    {
        return new Document
        {
            OwnerId = ownerId,
            Country = "BR",
            Type = "PASSPORT",
            Name = name,
            Number = "FZ123456",
            IssuedAt = new DateOnly(2024, 1, 10),
            ExpiresAt = expiresAt,
            CreatedAt = createdAt
        };
    }

    private static async Task<string[]> ListNamesAsync(DocumentService service, Guid ownerId, DocumentSort? sort, IReadOnlyCollection<DocumentStatus>? statuses = null)
    {
        var page = await service.ListAsync(ownerId, 1, 10, statuses, Today, sort: sort);
        return page.Items.Select(item => item.Name).ToArray();
    }

    [Fact]
    public async Task ListAsync_SortByCreated_ReturnsOldestFirst()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithThreeDocumentsAsync(context);

        // Act
        var names = await ListNamesAsync(service, ownerId, DocumentSort.Created);

        // Assert
        Assert.Equal(["Visa", "Driver license", "Passport"], names);
    }

    [Fact]
    public async Task ListAsync_SortByNewest_ReturnsNewestFirst()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithThreeDocumentsAsync(context);

        // Act
        var names = await ListNamesAsync(service, ownerId, DocumentSort.Newest);

        // Assert
        Assert.Equal(["Passport", "Driver license", "Visa"], names);
    }

    [Fact]
    public async Task ListAsync_SortByName_ReturnsAToZ()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithThreeDocumentsAsync(context);

        // Act
        var names = await ListNamesAsync(service, ownerId, DocumentSort.Name);

        // Assert
        Assert.Equal(["Driver license", "Passport", "Visa"], names);
    }

    [Fact]
    public async Task ListAsync_SortByExpiry_ReturnsEarliestExpiryFirstAndNoExpiryDateLast()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithThreeDocumentsAsync(context);

        // Act
        var names = await ListNamesAsync(service, ownerId, DocumentSort.Expiry);

        // Assert
        Assert.Equal(["Passport", "Visa", "Driver license"], names);
    }

    [Fact]
    public async Task ListAsync_WithoutSort_ReturnsOldestFirst()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithThreeDocumentsAsync(context);

        // Act
        var names = await ListNamesAsync(service, ownerId, sort: null);

        // Assert
        Assert.Equal(["Visa", "Driver license", "Passport"], names);
    }

    [Fact]
    public async Task ListAsync_WithStatusAndSortByName_UsesTheGivenSort()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithThreeDocumentsAsync(context);

        // Act
        // Without a sort, a status filter lists by expiry (Passport, Visa, Driver license).
        var names = await ListNamesAsync(service, ownerId, DocumentSort.Name, [DocumentStatus.Valid, DocumentStatus.Expired]);

        // Assert
        Assert.Equal(["Driver license", "Passport", "Visa"], names);
    }
}
