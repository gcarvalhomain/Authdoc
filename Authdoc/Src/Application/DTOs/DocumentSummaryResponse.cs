using Authdoc.Models;
using Authdoc.Models.Entities;

namespace Authdoc.Application.DTOs;

// The answer of GET /api/documents/summary: how many of the user's documents
// are in each status, and the ones that need attention first.
// (docs/contracts/document-expiry-notifications.md, part B4)
public sealed record DocumentSummaryResponse
{
    // The most items in NeedsAttention. The Home page shows a short list, not all of them.
    public const int NeedsAttentionLimit = 5;

    public required int Total { get; init; }
    public required int Valid { get; init; }
    public required int ExpiringSoon { get; init; }
    public required int Expired { get; init; }

    // Expired and expiring soon documents, the earliest expiry date first.
    public required IReadOnlyList<DocumentAttentionResponse> NeedsAttention { get; init; }
}

// A short view of a document for the notice: no number, no description and no file,
// because the Home page does not need them.
public sealed record DocumentAttentionResponse
{
    public required Guid Id { get; init; }
    public required string Country { get; init; }
    public required string Type { get; init; }
    public required string Name { get; init; }
    public required DateOnly ExpiresAt { get; init; }

    // Expired or ExpiringSoon.
    public required string Status { get; init; }

    // ExpiresAt minus today, in days: 0 expires today, a negative number is the days since it expired.
    public required int DaysLeft { get; init; }

    // Only documents with an expiry date need attention, so the caller passes that date.
    public static DocumentAttentionResponse From(Document document, DateOnly expiresAt, DateOnly today)
    {
        return new DocumentAttentionResponse
        {
            Id = document.Id,
            Country = document.Country,
            Type = document.Type,
            Name = document.Name,
            ExpiresAt = expiresAt,
            Status = DocumentValidity.Calculate(expiresAt, today).ToString(),
            DaysLeft = expiresAt.DayNumber - today.DayNumber
        };
    }
}
