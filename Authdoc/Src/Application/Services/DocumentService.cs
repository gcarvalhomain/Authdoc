using Authdoc.Application.DTOs;
using Authdoc.Data;
using Authdoc.Models;
using Authdoc.Models.Entities;
using Authdoc.Storage;
using Authdoc.Validators;
using Microsoft.EntityFrameworkCore;

namespace Authdoc.Application.Services;

public class DocumentService
{
    private readonly ManagerDbContext _context;
    private readonly IFileStorage _fileStorage;

    public DocumentService(ManagerDbContext context, IFileStorage fileStorage)
    {
        _context = context;
        _fileStorage = fileStorage;
    }

    // Saves the file of a document, replacing the old one, and returns the updated document.
    // null: no such document for this owner. The endpoint already checked size and type.
    public async Task<DocumentResponse?> SaveFileAsync(Guid ownerId, Guid id, string fileName, string contentType, long sizeBytes, Stream content)
    {
        var document = await FindOwnedAsync(ownerId, id);
        if (document is null)
        {
            return null;
        }

        // The bytes first, then the details. If saving the details fails, the next
        // upload writes to the same path, so no extra file is left behind.
        await _fileStorage.SaveAsync(FilePath(document), content, contentType);

        var now = DateTime.UtcNow;
        document.FileName = fileName;
        document.FileContentType = contentType;
        document.FileSizeBytes = sizeBytes;
        document.FileUploadedAt = now;
        document.UpdatedAt = now;
        await _context.SaveChangesAsync();

        return DocumentResponse.From(document);
    }

    // Where the file of a document lives in the storage. Never the name the user gave the file.
    internal static string FilePath(Document document)
    {
        return $"{document.OwnerId}/{document.Id}";
    }

    public async Task<DocumentResponse> CreateAsync(Guid ownerId, CreateDocumentRequest request)
    {
        var now = DateTime.UtcNow;
        var document = new Document
        {
            OwnerId = ownerId,
            // The endpoint already checked the country, so it is not null here.
            Country = request.Country!,
            Type = request.Type,
            Name = request.Name,
            Number = request.Number,
            Description = request.Description,
            IssuedAt = request.IssuedAt,
            ExpiresAt = request.ExpiresAt,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Documents.Add(document);
        await _context.SaveChangesAsync();

        return DocumentResponse.From(document);
    }

    // statuses: when given, only documents with one of these statuses, the earliest expiry date
    // first (no expiry date last). Without it, all the documents, the oldest first.
    // today: the date of the rule; tests pass a fixed one, the API uses today in UTC.
    // search: when given, only documents whose name, number or description contains it (see WithSearch).
    // sort: when given, it replaces the default order above (see Sorted).
    public async Task<PagedResponse<DocumentResponse>> ListAsync(
        Guid ownerId,
        int page,
        int pageSize,
        IReadOnlyCollection<DocumentStatus>? statuses = null,
        DateOnly? today = null,
        string? search = null,
        DocumentSort? sort = null)
    {
        var ownerDocuments = _context.Documents.Where(document => document.OwnerId == ownerId);
        var isFiltered = statuses is { Count: > 0 };

        if (isFiltered)
        {
            ownerDocuments = WithStatus(ownerDocuments, statuses!, today ?? TodayInUtc());
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            ownerDocuments = WithSearch(ownerDocuments, search.Trim());
        }

        var totalCount = await ownerDocuments.CountAsync();

        // (page - 1) * pageSize may not fit in an int, so the skip is calculated as a long.
        var skip = (long)(page - 1) * pageSize;

        var documents = new List<Document>();

        // A page after the last one has no items, so the query is not needed.
        if (skip < totalCount)
        {
            var order = sort ?? (isFiltered ? DocumentSort.Expiry : DocumentSort.Created);

            documents = await Sorted(ownerDocuments, order)
                .Skip((int)skip)
                .Take(pageSize)
                .ToListAsync();
        }

        return new PagedResponse<DocumentResponse>
        {
            Items = documents.Select(DocumentResponse.From).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    // The numbers of the user's documents by status, and the ones that need attention first.
    public async Task<DocumentSummaryResponse> GetSummaryAsync(Guid ownerId, DateOnly? today = null)
    {
        var day = today ?? TodayInUtc();
        var limit = ExpiringSoonLimit(day);
        var ownerDocuments = _context.Documents.Where(document => document.OwnerId == ownerId);

        var total = await ownerDocuments.CountAsync();
        var expired = await ownerDocuments.CountAsync(document => document.ExpiresAt < day);
        var expiringSoon = await ownerDocuments.CountAsync(document => document.ExpiresAt >= day && document.ExpiresAt <= limit);

        // A document without an expiry date never matches "<= limit", so only dated ones come back.
        var needsAttention = await ownerDocuments
            .Where(document => document.ExpiresAt <= limit)
            .OrderBy(document => document.ExpiresAt)
            .ThenBy(document => document.Id)
            .Take(DocumentSummaryResponse.NeedsAttentionLimit)
            .ToListAsync();

        return new DocumentSummaryResponse
        {
            Total = total,
            Valid = total - expired - expiringSoon,
            ExpiringSoon = expiringSoon,
            Expired = expired,
            NeedsAttention = needsAttention
                .Select(document => DocumentAttentionResponse.From(document, document.ExpiresAt!.Value, day))
                .ToList()
        };
    }

    private static DateOnly TodayInUtc() => DateOnly.FromDateTime(DateTime.UtcNow);

    // The last day that is still "expiring soon" (see DocumentValidity).
    private static DateOnly ExpiringSoonLimit(DateOnly today) => today.AddDays(DocumentValidity.ExpiringSoonDays);

    // The status rule of DocumentValidity, written as a database filter, so the pagination
    // counts only the matching documents. A null ExpiresAt is false in every comparison,
    // so a document without an expiry date is only "Valid".
    private static IQueryable<Document> WithStatus(
        IQueryable<Document> documents,
        IReadOnlyCollection<DocumentStatus> statuses,
        DateOnly today)
    {
        var limit = ExpiringSoonLimit(today);
        var wantsValid = statuses.Contains(DocumentStatus.Valid);
        var wantsExpiringSoon = statuses.Contains(DocumentStatus.ExpiringSoon);
        var wantsExpired = statuses.Contains(DocumentStatus.Expired);

        return documents.Where(document =>
            (wantsValid && (document.ExpiresAt == null || document.ExpiresAt > limit)) ||
            (wantsExpiringSoon && document.ExpiresAt >= today && document.ExpiresAt <= limit) ||
            (wantsExpired && document.ExpiresAt < today));
    }

    // The Id at the end makes the order stable, so a document never shows on two pages.
    private static IQueryable<Document> Sorted(IQueryable<Document> documents, DocumentSort sort)
    {
        return sort switch
        {
            DocumentSort.Newest => documents
                .OrderByDescending(document => document.CreatedAt)
                .ThenBy(document => document.Id),
            DocumentSort.Name => documents
                .OrderBy(document => document.Name)
                .ThenBy(document => document.Id),
            DocumentSort.Expiry => documents
                .OrderBy(document => document.ExpiresAt == null)
                .ThenBy(document => document.ExpiresAt)
                .ThenBy(document => document.Id),
            _ => documents
                .OrderBy(document => document.CreatedAt)
                .ThenBy(document => document.Id)
        };
    }

    // Name, number or description containing the text, ignoring case. The number also matches
    // the text without separators, because numbers are saved without them: "123.456.789-09"
    // finds "12345678909". A text made only of separators skips that part, or it would match every number.
    // ToLower on both sides keeps the search case-insensitive in every database (SQL Server already is).
    private static IQueryable<Document> WithSearch(IQueryable<Document> documents, string search)
    {
        var text = search.ToLowerInvariant();
        var number = DocumentNumber.RemoveSeparators(search);
        var hasNumber = number.Length > 0;

        return documents.Where(document =>
            document.Name.ToLower().Contains(text) ||
            document.Number.ToLower().Contains(text) ||
            (hasNumber && document.Number.Contains(number)) ||
            (document.Description != null && document.Description.ToLower().Contains(text)));
    }

    public async Task<DocumentResponse?> GetByIdAsync(Guid ownerId, Guid id)
    {
        var document = await FindOwnedAsync(ownerId, id);
        if (document is null)
        {
            return null;
        }

        return DocumentResponse.From(document);
    }

    public async Task<DocumentResponse?> UpdateAsync(Guid ownerId, Guid id, UpdateDocumentRequest request)
    {
        var document = await FindOwnedAsync(ownerId, id);
        if (document is null)
        {
            return null;
        }

        document.Country = request.Country!;
        document.Type = request.Type;
        document.Name = request.Name;
        document.Number = request.Number;
        document.Description = request.Description;
        document.IssuedAt = request.IssuedAt;
        document.ExpiresAt = request.ExpiresAt;
        document.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return DocumentResponse.From(document);
    }

    public async Task<bool> DeleteAsync(Guid ownerId, Guid id)
    {
        var document = await FindOwnedAsync(ownerId, id);
        if (document is null)
        {
            return false;
        }

        _context.Documents.Remove(document);
        await _context.SaveChangesAsync();

        // The file goes with the document. After the database, so a failure here
        // leaves at most a file that nobody can reach, never a document without its file.
        if (document.FileName is not null)
        {
            await _fileStorage.DeleteAsync(FilePath(document));
        }

        return true;
    }

    // Opens the file of a document to download it.
    public async Task<(DocumentFileResult Result, DocumentFileResponse? File, Stream? Content)> OpenFileAsync(Guid ownerId, Guid id)
    {
        var document = await FindOwnedAsync(ownerId, id);
        if (document is null)
        {
            return (DocumentFileResult.DocumentNotFound, null, null);
        }

        var file = DocumentFileResponse.From(document);
        if (file is null)
        {
            return (DocumentFileResult.FileNotFound, null, null);
        }

        var content = await _fileStorage.OpenReadAsync(FilePath(document));
        if (content is null)
        {
            // The details say there is a file, but the storage has none.
            return (DocumentFileResult.FileNotFound, null, null);
        }

        return (DocumentFileResult.Success, file, content);
    }

    // Removes the file of a document. The document stays.
    public async Task<DocumentFileResult> DeleteFileAsync(Guid ownerId, Guid id)
    {
        var document = await FindOwnedAsync(ownerId, id);
        if (document is null)
        {
            return DocumentFileResult.DocumentNotFound;
        }

        if (document.FileName is null)
        {
            return DocumentFileResult.FileNotFound;
        }

        await _fileStorage.DeleteAsync(FilePath(document));

        document.FileName = null;
        document.FileContentType = null;
        document.FileSizeBytes = null;
        document.FileUploadedAt = null;
        document.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return DocumentFileResult.Success;
    }

    // A document of another user is treated as if it did not exist.
    private Task<Document?> FindOwnedAsync(Guid ownerId, Guid id)
    {
        return _context.Documents
            .FirstOrDefaultAsync(document => document.Id == id && document.OwnerId == ownerId);
    }
}

public enum DocumentFileResult
{
    Success,
    DocumentNotFound,
    FileNotFound
}
