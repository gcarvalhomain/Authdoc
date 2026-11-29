using Authdoc.Application.DTOs;
using Authdoc.Data;
using Authdoc.Models.Entities;
using Authdoc.Storage;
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
    private static string FilePath(Document document)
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

    public async Task<PagedResponse<DocumentResponse>> ListAsync(Guid ownerId, int page, int pageSize)
    {
        var ownerDocuments = _context.Documents.Where(document => document.OwnerId == ownerId);

        var totalCount = await ownerDocuments.CountAsync();

        // (page - 1) * pageSize may not fit in an int, so the skip is calculated as a long.
        var skip = (long)(page - 1) * pageSize;

        var documents = new List<Document>();

        // A page after the last one has no items, so the query is not needed.
        if (skip < totalCount)
        {
            documents = await ownerDocuments
                .OrderBy(document => document.CreatedAt)
                .ThenBy(document => document.Id)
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
