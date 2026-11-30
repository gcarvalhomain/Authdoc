using Authdoc.Application.Services;
using Authdoc.Data;
using Authdoc.Models;
using Authdoc.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Authdoc.Tests;

// The expiry summary and the status filter of the list
// (docs/contracts/document-expiry-notifications.md, part B4).
public class DocumentSummaryServiceTests
{
    // A fixed "today", so the limits of the rule are exact in every test.
    private static readonly DateOnly Today = new(2026, 6, 15);

    private static ManagerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ManagerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ManagerDbContext(options);
    }

    private static Document NewDocument(Guid ownerId, string name, DateOnly? expiresAt)
    {
        return new Document
        {
            OwnerId = ownerId,
            Country = "BR",
            Type = "PASSPORT",
            Name = name,
            Number = "FZ123456",
            IssuedAt = new DateOnly(2020, 1, 10),
            ExpiresAt = expiresAt,
            CreatedAt = DateTime.UtcNow
        };
    }

    // One document on each side of every limit of the rule.
    private static List<Document> DocumentsAroundTheLimits(Guid ownerId)
    {
        return
        [
            NewDocument(ownerId, "Expired yesterday", Today.AddDays(-1)),
            NewDocument(ownerId, "Expires today", Today),
            NewDocument(ownerId, "Expires in 30 days", Today.AddDays(30)),
            NewDocument(ownerId, "Expires in 31 days", Today.AddDays(31)),
            NewDocument(ownerId, "No expiry date", null)
        ];
    }

    [Fact]
    public async Task GetSummaryAsync_WithDocumentsAroundTheLimits_CountsEachStatus()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(DocumentsAroundTheLimits(ownerId));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var summary = await service.GetSummaryAsync(ownerId, Today);

        // Assert
        Assert.Equal(5, summary.Total);
        Assert.Equal(1, summary.Expired);
        Assert.Equal(2, summary.ExpiringSoon);
        Assert.Equal(2, summary.Valid);
    }

    [Fact]
    public async Task GetSummaryAsync_WithDocumentsAroundTheLimits_ListsThoseThatNeedAttentionEarliestFirst()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(DocumentsAroundTheLimits(ownerId));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var summary = await service.GetSummaryAsync(ownerId, Today);

        // Assert
        Assert.Equal(
            ["Expired yesterday", "Expires today", "Expires in 30 days"],
            summary.NeedsAttention.Select(item => item.Name));
        Assert.Equal([-1, 0, 30], summary.NeedsAttention.Select(item => item.DaysLeft));
        Assert.Equal(["Expired", "ExpiringSoon", "ExpiringSoon"], summary.NeedsAttention.Select(item => item.Status));
    }

    [Fact]
    public async Task GetSummaryAsync_WithMoreThanFiveNeedingAttention_ReturnsTheFiveEarliest()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        for (var day = 7; day >= 1; day--)
        {
            context.Documents.Add(NewDocument(ownerId, $"Expires in {day} days", Today.AddDays(day)));
        }
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var summary = await service.GetSummaryAsync(ownerId, Today);

        // Assert
        Assert.Equal(7, summary.ExpiringSoon);
        Assert.Equal([1, 2, 3, 4, 5], summary.NeedsAttention.Select(item => item.DaysLeft));
    }

    [Fact]
    public async Task GetSummaryAsync_WithDocumentsOfAnotherUser_CountsOnlyOwnDocuments()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.Add(NewDocument(ownerId, "Mine", Today.AddDays(5)));
        context.Documents.Add(NewDocument(Guid.NewGuid(), "Not mine", Today.AddDays(-5)));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var summary = await service.GetSummaryAsync(ownerId, Today);

        // Assert
        Assert.Equal(1, summary.Total);
        Assert.Equal(0, summary.Expired);
        Assert.Equal("Mine", Assert.Single(summary.NeedsAttention).Name);
    }

    [Fact]
    public async Task GetSummaryAsync_WithoutDocuments_ReturnsZeros()
    {
        // Arrange
        using var context = CreateContext();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var summary = await service.GetSummaryAsync(Guid.NewGuid(), Today);

        // Assert
        Assert.Equal(0, summary.Total);
        Assert.Equal(0, summary.Valid);
        Assert.Empty(summary.NeedsAttention);
    }

    [Fact]
    public async Task ListAsync_WithStatusExpired_ReturnsOnlyExpiredDocuments()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(DocumentsAroundTheLimits(ownerId));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var page = await service.ListAsync(ownerId, 1, 10, [DocumentStatus.Expired], Today);

        // Assert
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("Expired yesterday", Assert.Single(page.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithExpiredAndExpiringSoon_ReturnsBothEarliestExpiryFirst()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(DocumentsAroundTheLimits(ownerId));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var page = await service.ListAsync(
            ownerId, 1, 10, [DocumentStatus.ExpiringSoon, DocumentStatus.Expired], Today);

        // Assert
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(
            ["Expired yesterday", "Expires today", "Expires in 30 days"],
            page.Items.Select(item => item.Name));
    }

    [Fact]
    public async Task ListAsync_WithStatusValid_ReturnsDocumentsWithoutExpiryDateLast()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(DocumentsAroundTheLimits(ownerId));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var page = await service.ListAsync(ownerId, 1, 10, [DocumentStatus.Valid], Today);

        // Assert
        Assert.Equal(["Expires in 31 days", "No expiry date"], page.Items.Select(item => item.Name));
    }

    [Fact]
    public async Task ListAsync_WithStatusFilterAndSmallPages_CountsOnlyFilteredDocuments()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(DocumentsAroundTheLimits(ownerId));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var page = await service.ListAsync(ownerId, 2, 2, [DocumentStatus.ExpiringSoon, DocumentStatus.Expired], Today);

        // Assert
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal("Expires in 30 days", Assert.Single(page.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithStatusFilterAndDocumentsOfAnotherUser_ReturnsOnlyOwnDocuments()
    {
        // Arrange
        using var context = CreateContext();
        var ownerId = Guid.NewGuid();
        context.Documents.Add(NewDocument(ownerId, "Mine", Today.AddDays(-2)));
        context.Documents.Add(NewDocument(Guid.NewGuid(), "Not mine", Today.AddDays(-3)));
        await context.SaveChangesAsync();
        var service = new DocumentService(context, new InMemoryFileStorage());

        // Act
        var page = await service.ListAsync(ownerId, 1, 10, [DocumentStatus.Expired], Today);

        // Assert
        Assert.Equal("Mine", Assert.Single(page.Items).Name);
    }
}
