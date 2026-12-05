using System;
using System.Security.Claims;
using Authdoc.Application.DTOs;
using Authdoc.Application.Services;
using Authdoc.Models;
using Authdoc.Models.Entities;
using Authdoc.Responses;
using Authdoc.Validators;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Authdoc.Endpoints;

public static class EndpointsDocument
{
    private const int MaxPageSize = 100;
    private const int SearchMaxLength = 100;

    public static void MapDocumentEndpoints(this WebApplication app)
    {
        app.MapPost("/api/documents", async (CreateDocumentRequest request, ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                request.Country = NormalizeCode(request.Country);
                request.Type = NormalizeCode(request.Type);
                request.Name = NormalizeText(request.Name);
                request.Number = DocumentNumber.Normalize(request.Type, request.Number);
                request.Description = NormalizeOptionalText(request.Description);

                var validationError = Validate(request.Country, request.Type, request.Name, request.Number, request.Description, request.IssuedAt, request.ExpiresAt);
                if (validationError is not null)
                {
                    return Results.BadRequest(validationError);
                }

                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var document = await documentService.CreateAsync(ownerId, request);

                return Results.Created($"/api/documents/{document.Id}", document);
            })
            .RequireAuthorization();
        app.MapGet("/api/documents/{id}", async (Guid id, ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var document = await documentService.GetByIdAsync(ownerId, id);
                if (document is null)
                {
                    return Results.NotFound(ApiErrors.DocumentNotFound);
                }

                return Results.Ok(document);
            })
            .RequireAuthorization();
        // ?status=Expired&status=ExpiringSoon: only documents with one of these statuses, the most urgent first.
        app.MapGet("/api/documents", async (ClaimsPrincipal currentUser, DocumentService documentService, [FromQuery] string[]? status, string? search, string? sort, int page = 1, int pageSize = 10) =>
            {
                search = search?.Trim();
                if (search?.Length > SearchMaxLength)
                {
                    return Results.BadRequest(ApiErrors.SearchTooLong);
                }

                if (page < 1)
                {
                    return Results.BadRequest(ApiErrors.PageInvalid);
                }

                if (pageSize < 1 || pageSize > MaxPageSize)
                {
                    return Results.BadRequest(ApiErrors.PageSizeInvalid);
                }

                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var statusError = ValidateStatuses(status, out var statuses);
                if (statusError is not null)
                {
                    return Results.BadRequest(statusError);
                }

                var sortError = ValidateSort(sort, out var documentSort);
                if (sortError is not null)
                {
                    return Results.BadRequest(sortError);
                }

                var documents = await documentService.ListAsync(ownerId, page, pageSize, statuses, search: search, sort: documentSort);

                return Results.Ok(documents);
            })
            .RequireAuthorization();

        // A literal segment wins over a parameter in ASP.NET Core routing,
        // so "summary" is never read as the {id} of /api/documents/{id}.
        app.MapGet("/api/documents/summary", async (ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var summary = await documentService.GetSummaryAsync(ownerId);

                return Results.Ok(summary);
            })
            .RequireAuthorization();
        app.MapPut("/api/documents/{id}", async (Guid id, UpdateDocumentRequest request, ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                request.Country = NormalizeCode(request.Country);
                request.Type = NormalizeCode(request.Type);
                request.Name = NormalizeText(request.Name);
                request.Number = DocumentNumber.Normalize(request.Type, request.Number);
                request.Description = NormalizeOptionalText(request.Description);

                var validationError = Validate(request.Country, request.Type, request.Name, request.Number, request.Description, request.IssuedAt, request.ExpiresAt);
                if (validationError is not null)
                {
                    return Results.BadRequest(validationError);
                }

                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var document = await documentService.UpdateAsync(ownerId, id, request);
                if (document is null)
                {
                    return Results.NotFound(ApiErrors.DocumentNotFound);
                }

                return Results.Ok(document);
            })
            .RequireAuthorization();
        app.MapDelete("/api/documents/{id}", async (Guid id, ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var deleted = await documentService.DeleteAsync(ownerId, id);
                if (!deleted)
                {
                    return Results.NotFound(ApiErrors.DocumentNotFound);
                }

                return Results.NoContent();
            })
            .RequireAuthorization();
        // Not /api/documents/types: /api/documents/{id} would read "types" as an id.
        app.MapGet("/api/document-types", () => Results.Ok(DocumentTypesResponse.From(DocumentTypes.Countries)))
            .RequireAuthorization();
        app.MapPut("/api/documents/{id}/file", async (Guid id, HttpRequest request, ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                IFormFile? file;
                try
                {
                    file = await ReadFileAsync(request);
                }
                catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
                {
                    // The body is larger than the request size limit below.
                    return Results.BadRequest(ApiErrors.FileTooLarge);
                }
                catch (InvalidDataException)
                {
                    // A multipart body that cannot be read, for example without its boundary.
                    return Results.BadRequest(ApiErrors.FileRequired);
                }

                if (file is null || file.Length == 0)
                {
                    return Results.BadRequest(ApiErrors.FileRequired);
                }

                if (file.Length > DocumentFile.MaxSizeBytes)
                {
                    return Results.BadRequest(ApiErrors.FileTooLarge);
                }

                var contentType = await DetectContentTypeAsync(file);
                if (contentType is null)
                {
                    return Results.BadRequest(ApiErrors.FileTypeInvalid);
                }

                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var fileName = DocumentFile.CleanFileName(file.FileName, contentType);
                await using var content = file.OpenReadStream();
                var document = await documentService.SaveFileAsync(ownerId, id, fileName, contentType, file.Length, content);
                if (document is null)
                {
                    return Results.NotFound(ApiErrors.DocumentNotFound);
                }

                return Results.Ok(document);
            })
            .RequireAuthorization()
            // Antiforgery protects forms sent with cookies. This API reads the token from the
            // Authorization header, which another site cannot send, so it does not apply here.
            .DisableAntiforgery()
            // 10 MB of file plus room for the multipart boundaries and headers.
            .WithMetadata(new RequestSizeLimitAttribute(UploadRequestSizeLimit));
        app.MapGet("/api/documents/{id}/file", async (Guid id, HttpResponse response, ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var (result, file, content) = await documentService.OpenFileAsync(ownerId, id);
                if (result == DocumentFileResult.DocumentNotFound)
                {
                    return Results.NotFound(ApiErrors.DocumentNotFound);
                }

                if (result == DocumentFileResult.FileNotFound)
                {
                    return Results.NotFound(ApiErrors.FileNotFound);
                }

                // A personal document must not stay in a browser or proxy cache, and the
                // browser must not guess another type than the one the API checked.
                response.Headers.CacheControl = "no-store";
                response.Headers.XContentTypeOptions = "nosniff";

                // fileDownloadName makes it "Content-Disposition: attachment" with the name.
                // The stream is closed after it is sent.
                return Results.File(content!, file!.ContentType, fileDownloadName: file.FileName);
            })
            .RequireAuthorization();
        app.MapDelete("/api/documents/{id}/file", async (Guid id, ClaimsPrincipal currentUser, DocumentService documentService) =>
            {
                if (!TryGetUserId(currentUser, out var ownerId))
                {
                    return Results.Json(ApiErrors.Unauthorized, statusCode: StatusCodes.Status401Unauthorized);
                }

                var result = await documentService.DeleteFileAsync(ownerId, id);
                return result switch
                {
                    DocumentFileResult.DocumentNotFound => Results.NotFound(ApiErrors.DocumentNotFound),
                    DocumentFileResult.FileNotFound => Results.NotFound(ApiErrors.FileNotFound),
                    _ => Results.NoContent()
                };
            })
            .RequireAuthorization();
    }

    private const long UploadRequestSizeLimit = DocumentFile.MaxSizeBytes + 1024 * 1024;

    // The form is read here, not bound by the framework, so that every failure
    // (not multipart, no "file" field) answers FILE_REQUIRED in the API error format.
    private static async Task<IFormFile?> ReadFileAsync(HttpRequest request)
    {
        if (!request.HasFormContentType)
        {
            return null;
        }

        var form = await request.ReadFormAsync();
        return form.Files.GetFile("file");
    }

    // Reads the first bytes of the file to know what it really is.
    private static async Task<string?> DetectContentTypeAsync(IFormFile file)
    {
        var header = new byte[DocumentFile.SignatureLength];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
        return DocumentFile.DetectContentType(header.AsSpan(0, read));
    }

    // Each value must be the name of a status (any case). A number like "1" is refused too,
    // although Enum.TryParse would accept it, because the contract lists only the names.
    private static ErrorResponse? ValidateStatuses(string[]? values, out IReadOnlyCollection<DocumentStatus> statuses)
    {
        var parsed = new HashSet<DocumentStatus>();
        statuses = parsed;

        foreach (var value in values ?? [])
        {
            var isName = !string.IsNullOrWhiteSpace(value) && value.All(char.IsLetter);
            if (!isName || !Enum.TryParse<DocumentStatus>(value, ignoreCase: true, out var documentStatus))
            {
                return ApiErrors.StatusInvalid;
            }

            parsed.Add(documentStatus);
        }

        return null;
    }

    // No value (or only spaces) keeps the default order. A value must be the name of a DocumentSort,
    // in any case; only letters, so a number like "1" is not read as the enum value 1.
    private static ErrorResponse? ValidateSort(string? value, out DocumentSort? sort)
    {
        sort = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var isName = value.All(char.IsLetter);
        if (!isName || !Enum.TryParse<DocumentSort>(value, ignoreCase: true, out var parsed))
        {
            return ApiErrors.SortInvalid;
        }

        sort = parsed;
        return null;
    }

    private static bool TryGetUserId(ClaimsPrincipal currentUser, out Guid userId)
    {
        return Guid.TryParse(currentUser.FindFirst(ClaimTypes.NameIdentifier)?.Value, out userId);
    }

    private static string NormalizeText(string? value)
    {
        return value?.Trim() ?? string.Empty;
    }

    private static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    // Country and type codes are accepted in any case: "br" is saved as "BR".
    private static string NormalizeCode(string? value)
    {
        return NormalizeText(value).ToUpperInvariant();
    }

    // The order of the checks is the one in the contract
    // (docs/contracts/documents-countries-status-files.md): the first error found is returned.
    private static ErrorResponse? Validate(string country, string type, string name, string number, string? description, DateOnly issuedAt, DateOnly? expiresAt)
    {
        if (string.IsNullOrWhiteSpace(country))
        {
            return ApiErrors.CountryRequired;
        }

        if (DocumentTypes.FindCountry(country) is null)
        {
            return ApiErrors.CountryInvalid;
        }

        if (string.IsNullOrWhiteSpace(type))
        {
            return ApiErrors.TypeRequired;
        }

        var rule = DocumentTypes.FindType(country, type);
        if (rule is null)
        {
            return ApiErrors.TypeInvalid;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return ApiErrors.NameRequired;
        }

        if (name.Length > Document.NameMaxLength)
        {
            return ApiErrors.NameTooLong;
        }

        if (string.IsNullOrWhiteSpace(number))
        {
            return ApiErrors.NumberRequired;
        }

        // Only OTHER has free text. Any other type is limited by its pattern.
        if (type == DocumentTypes.Other && number.Length > Document.NumberMaxLength)
        {
            return ApiErrors.NumberTooLong;
        }

        if (!rule.Matches(number))
        {
            return ApiErrors.NumberInvalid;
        }

        if (description is not null && description.Length > Document.DescriptionMaxLength)
        {
            return ApiErrors.DescriptionTooLong;
        }

        if (issuedAt == default)
        {
            return ApiErrors.IssuedAtRequired;
        }

        // The client can be up to one day ahead of UTC, so tomorrow (UTC) is still accepted.
        var latestIssueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        if (issuedAt > latestIssueDate)
        {
            return ApiErrors.IssuedAtInFuture;
        }

        if (expiresAt is not null && expiresAt <= issuedAt)
        {
            return ApiErrors.ExpiresAtBeforeIssuedAt;
        }

        return null;
    }
}
