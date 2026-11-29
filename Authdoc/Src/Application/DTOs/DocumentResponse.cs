using Authdoc.Models;
using Authdoc.Models.Entities;

namespace Authdoc.Application.DTOs;

public sealed record DocumentResponse
{
    public required Guid Id { get; init; }
    public required string Country { get; init; }
    public required string Type { get; init; }
    public required string Name { get; init; }
    public required string Number { get; init; }
    public required string? Description { get; init; }
    public required DateOnly IssuedAt { get; init; }
    public required DateOnly? ExpiresAt { get; init; }
    // Valid, ExpiringSoon or Expired (see DocumentValidity).
    public required string Status { get; init; }
    // null when the document has no file.
    public required DocumentFileResponse? File { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required DateTime UpdatedAt { get; init; }

    public static DocumentResponse From(Document document)
    {
        return new DocumentResponse
        {
            Id = document.Id,
            Country = document.Country,
            Type = document.Type,
            Name = document.Name,
            Number = document.Number,
            Description = document.Description,
            IssuedAt = document.IssuedAt,
            ExpiresAt = document.ExpiresAt,
            // "Today" is the date in UTC, as the contract says.
            Status = DocumentValidity.Calculate(document.ExpiresAt, DateOnly.FromDateTime(DateTime.UtcNow)).ToString(),
            File = DocumentFileResponse.From(document),
            CreatedAt = document.CreatedAt,
            UpdatedAt = document.UpdatedAt
        };
    }
}

public sealed record DocumentFileResponse
{
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTime UploadedAt { get; init; }

    // The four file fields are always saved together, so one of them is enough to know.
    public static DocumentFileResponse? From(Document document)
    {
        if (document.FileName is null)
        {
            return null;
        }

        return new DocumentFileResponse
        {
            FileName = document.FileName,
            ContentType = document.FileContentType!,
            SizeBytes = document.FileSizeBytes!.Value,
            UploadedAt = document.FileUploadedAt!.Value
        };
    }
}
