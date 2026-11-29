using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Authdoc.Application.DTOs;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

public class DocumentFileEndpointsTests : IClassFixture<AuthdocApiFactory>
{
    private static readonly byte[] PdfContent = Encoding.ASCII.GetBytes("%PDF-1.7\nfake test pdf");
    private static readonly byte[] PngContent = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];

    private readonly AuthdocApiFactory _factory;

    public DocumentFileEndpointsTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    // The same body that the browser sends with a FormData that has a "file" field.
    private static MultipartFormDataContent FileForm(byte[] content, string fileName, string field = "file")
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { file, field, fileName } };
    }

    private static string StoragePath(UserResponse owner, DocumentResponse document)
    {
        return $"{owner.Id}/{document.Id}";
    }

    [Fact]
    public async Task UploadFile_WithPdf_Returns200WithFileDetails()
    {
        // Arrange
        var (client, user) = await _factory.CreateUserClientAsync("file-upload@gmail.com");
        var document = await client.CreateDocumentAsync();

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(PdfContent, "scan.pdf"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.Equal("scan.pdf", updated!.File!.FileName);
        Assert.Equal("application/pdf", updated.File.ContentType);
        Assert.Equal(PdfContent.Length, updated.File.SizeBytes);
        Assert.Equal(PdfContent, _factory.FileStorage.Find(StoragePath(user, document)));
    }

    [Fact]
    public async Task UploadFile_WithJsonBody_Returns400FileRequired()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("file-json@gmail.com");
        var document = await client.CreateDocumentAsync();

        // Act
        var response = await client.PutAsJsonAsync($"/api/documents/{document.Id}/file", new { file = "scan.pdf" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_REQUIRED", error!.Code);
    }

    [Fact]
    public async Task UploadFile_WithMultipartWithoutBoundary_Returns400FileRequired()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("file-no-boundary@gmail.com");
        var document = await client.CreateDocumentAsync();
        var body = new ByteArrayContent(PdfContent);
        body.Headers.ContentType = new MediaTypeHeaderValue("multipart/form-data");

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", body);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_REQUIRED", error!.Code);
    }

    [Fact]
    public async Task UploadFile_WithoutFileField_Returns400FileRequired()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("file-no-field@gmail.com");
        var document = await client.CreateDocumentAsync();

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(PdfContent, "scan.pdf", field: "picture"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_REQUIRED", error!.Code);
    }

    [Fact]
    public async Task UploadFile_WithEmptyFile_Returns400FileRequired()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("file-empty@gmail.com");
        var document = await client.CreateDocumentAsync();

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm([], "scan.pdf"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_REQUIRED", error!.Code);
    }

    [Fact]
    public async Task UploadFile_AboveTenMegabytes_Returns400FileTooLarge()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("file-large@gmail.com");
        var document = await client.CreateDocumentAsync();
        var content = new byte[10 * 1024 * 1024 + 1];
        PdfContent.CopyTo(content, 0);

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(content, "big.pdf"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_TOO_LARGE", error!.Code);
    }

    [Fact]
    public async Task UploadFile_WithProgramRenamedToPdf_Returns400FileTypeInvalid()
    {
        // Arrange
        var (client, user) = await _factory.CreateUserClientAsync("file-fake-pdf@gmail.com");
        var document = await client.CreateDocumentAsync();
        var program = Encoding.ASCII.GetBytes("MZ fake windows program");

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(program, "scan.pdf"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_TYPE_INVALID", error!.Code);
        Assert.Null(_factory.FileStorage.Find(StoragePath(user, document)));
    }

    [Fact]
    public async Task UploadFile_WithPngNamedPdf_SavesImagePng()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("file-png@gmail.com");
        var document = await client.CreateDocumentAsync();

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(PngContent, "photo.pdf"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.Equal("image/png", updated!.File!.ContentType);
    }

    [Fact]
    public async Task UploadFile_ToDocumentOfAnotherUser_Returns404DocumentNotFound()
    {
        // Arrange
        var (ownerClient, owner) = await _factory.CreateUserClientAsync("file-owner@gmail.com");
        var (otherClient, _) = await _factory.CreateUserClientAsync("file-intruder@gmail.com");
        var document = await ownerClient.CreateDocumentAsync();

        // Act
        var response = await otherClient.PutAsync($"/api/documents/{document.Id}/file", FileForm(PdfContent, "scan.pdf"));

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("DOCUMENT_NOT_FOUND", error!.Code);
        Assert.Null(_factory.FileStorage.Find(StoragePath(owner, document)));
    }

    [Fact]
    public async Task UploadFile_Twice_ReplacesTheFirstFile()
    {
        // Arrange
        var (client, user) = await _factory.CreateUserClientAsync("file-replace@gmail.com");
        var document = await client.CreateDocumentAsync();
        await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(PdfContent, "old.pdf"));

        // Act
        var response = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(PngContent, "new.png"));

        // Assert
        var updated = await response.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.Equal("new.png", updated!.File!.FileName);
        Assert.Equal(PngContent, _factory.FileStorage.Find(StoragePath(user, document)));
    }

    [Fact]
    public async Task UploadFile_WithoutToken_Returns401Unauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.PutAsync($"/api/documents/{Guid.NewGuid()}/file", FileForm(PdfContent, "scan.pdf"));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("UNAUTHORIZED", error!.Code);
    }

    // A document of a new user, with a PDF named "scan.pdf".
    private async Task<(HttpClient Client, UserResponse User, DocumentResponse Document)> DocumentWithFileAsync(string email)
    {
        var (client, user) = await _factory.CreateUserClientAsync(email);
        var document = await client.CreateDocumentAsync();
        var upload = await client.PutAsync($"/api/documents/{document.Id}/file", FileForm(PdfContent, "scan.pdf"));
        upload.EnsureSuccessStatusCode();
        return (client, user, document);
    }

    [Fact]
    public async Task DownloadFile_WithFile_ReturnsTheSameBytesAsAttachment()
    {
        // Arrange
        var (client, _, document) = await DocumentWithFileAsync("download-file@gmail.com");

        // Act
        var response = await client.GetAsync($"/api/documents/{document.Id}/file");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PdfContent, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("scan.pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task DownloadFile_WithoutFile_Returns404FileNotFound()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("download-no-file@gmail.com");
        var document = await client.CreateDocumentAsync();

        // Act
        var response = await client.GetAsync($"/api/documents/{document.Id}/file");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_NOT_FOUND", error!.Code);
    }

    [Fact]
    public async Task DownloadFile_OfAnotherUser_Returns404DocumentNotFound()
    {
        // Arrange
        var (_, _, document) = await DocumentWithFileAsync("download-owner@gmail.com");
        var (otherClient, _) = await _factory.CreateUserClientAsync("download-intruder@gmail.com");

        // Act
        var response = await otherClient.GetAsync($"/api/documents/{document.Id}/file");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("DOCUMENT_NOT_FOUND", error!.Code);
    }

    [Fact]
    public async Task DownloadFile_WithoutToken_Returns401Unauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync($"/api/documents/{Guid.NewGuid()}/file");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DeleteFile_WithFile_Returns204AndRemovesTheFile()
    {
        // Arrange
        var (client, user, document) = await DocumentWithFileAsync("delete-file@gmail.com");

        // Act
        var response = await client.DeleteAsync($"/api/documents/{document.Id}/file");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var saved = await client.GetFromJsonAsync<DocumentResponse>($"/api/documents/{document.Id}");
        Assert.Null(saved!.File);
        Assert.Null(_factory.FileStorage.Find(StoragePath(user, document)));
    }

    [Fact]
    public async Task DeleteFile_WithoutFile_Returns404FileNotFound()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("delete-no-file@gmail.com");
        var document = await client.CreateDocumentAsync();

        // Act
        var response = await client.DeleteAsync($"/api/documents/{document.Id}/file");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("FILE_NOT_FOUND", error!.Code);
    }

    [Fact]
    public async Task DeleteFile_OfAnotherUser_Returns404AndKeepsTheFile()
    {
        // Arrange
        var (_, owner, document) = await DocumentWithFileAsync("delete-file-owner@gmail.com");
        var (otherClient, _) = await _factory.CreateUserClientAsync("delete-file-intruder@gmail.com");

        // Act
        var response = await otherClient.DeleteAsync($"/api/documents/{document.Id}/file");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("DOCUMENT_NOT_FOUND", error!.Code);
        Assert.Equal(PdfContent, _factory.FileStorage.Find(StoragePath(owner, document)));
    }

    [Fact]
    public async Task DeleteDocument_WithFile_RemovesTheStoredFile()
    {
        // Arrange
        var (client, user, document) = await DocumentWithFileAsync("delete-document-file@gmail.com");

        // Act
        var response = await client.DeleteAsync($"/api/documents/{document.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(_factory.FileStorage.Find(StoragePath(user, document)));
    }
}
