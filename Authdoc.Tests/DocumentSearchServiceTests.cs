using Authdoc.Application.Services;
using Authdoc.Data;
using Authdoc.Models;
using Authdoc.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Authdoc.Tests;

// The search of DocumentService.ListAsync: name, number and description, ignoring case.
public class DocumentSearchServiceTests
{
    private static readonly DateOnly Today = new(2026, 6, 1);

    private static ManagerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ManagerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ManagerDbContext(options);
    }

    private static Document NewDocument(
        Guid ownerId,
        string name,
        string type = "PASSPORT",
        string number = "FZ123456",
        string? description = null,
        DateOnly? expiresAt = null)
    {
        return new Document
        {
            OwnerId = ownerId,
            Country = "BR",
            Type = type,
            Name = name,
            Number = number,
            Description = description,
            IssuedAt = new DateOnly(2024, 1, 10),
            ExpiresAt = expiresAt
        };
    }

    private static async Task<(DocumentService Service, Guid OwnerId)> CreateServiceWithAsync(
        ManagerDbContext context,
        params Func<Guid, Document>[] documents)
    {
        var ownerId = Guid.NewGuid();
        context.Documents.AddRange(documents.Select(newDocument => newDocument(ownerId)));
        await context.SaveChangesAsync();
        return (new DocumentService(context, new InMemoryFileStorage()), ownerId);
    }

    [Fact]
    public async Task ListAsync_WithSearchInOtherCase_ReturnsDocumentsWhoseNameContainsIt()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "My Passport"),
            owner => NewDocument(owner, "Driver license"));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, search: "passport");

        // Assert
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("My Passport", Assert.Single(result.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithSearch_ReturnsDocumentsWhoseDescriptionContainsIt()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "Passport", description: "Renew at the consulate"),
            owner => NewDocument(owner, "Visa"));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, search: "CONSULATE");

        // Assert
        Assert.Equal("Passport", Assert.Single(result.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithFormattedNumber_ReturnsTheDocumentWithTheSavedNumber()
    {
        // Arrange
        // Numbers are saved without separators; people type them as printed on the card.
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "CPF", type: "CPF", number: "12345678909"),
            owner => NewDocument(owner, "Passport"));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, search: "456.789-0");

        // Assert
        Assert.Equal("CPF", Assert.Single(result.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithPartOfAFreeTextNumber_ReturnsTheOtherDocument()
    {
        // Arrange
        // An OTHER document keeps its number as typed, separators included.
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "Gym card", type: DocumentTypes.Other, number: "ab-12/x"),
            owner => NewDocument(owner, "Passport"));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, search: "B-12/");

        // Assert
        Assert.Equal("Gym card", Assert.Single(result.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithSearchOfOnlySeparators_DoesNotMatchEveryNumber()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "Passport"),
            owner => NewDocument(owner, "Visa - tourism"));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, search: " - ");

        // Assert
        Assert.Equal("Visa - tourism", Assert.Single(result.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithSearchAndStatus_ReturnsOnlyDocumentsMatchingBoth()
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "Old passport", expiresAt: Today.AddDays(-1)),
            owner => NewDocument(owner, "New passport", expiresAt: Today.AddYears(5)),
            owner => NewDocument(owner, "Old visa", expiresAt: Today.AddDays(-1)));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, [DocumentStatus.Expired], Today, search: "passport");

        // Assert
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("Old passport", Assert.Single(result.Items).Name);
    }

    [Fact]
    public async Task ListAsync_WithSearch_NeverReturnsDocumentsOfOtherUsers()
    {
        // Arrange
        using var context = CreateContext();
        context.Documents.Add(NewDocument(Guid.NewGuid(), "Passport of someone else"));
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "Visa"));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, search: "passport");

        // Assert
        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.Items);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ListAsync_WithoutSearchText_ReturnsEveryDocument(string? search)
    {
        // Arrange
        using var context = CreateContext();
        var (service, ownerId) = await CreateServiceWithAsync(context,
            owner => NewDocument(owner, "Passport"),
            owner => NewDocument(owner, "Visa"));

        // Act
        var result = await service.ListAsync(ownerId, 1, 10, search: search);

        // Assert
        Assert.Equal(2, result.TotalCount);
    }
}
