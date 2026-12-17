using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Authdoc.Application.DTOs;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

// DELETE /api/auth/me: a user deletes their own account, after proving it is really them.
public class DeleteAccountTests : IClassFixture<AuthdocApiFactory>
{
    private const string Password = "Test-User-Password-123";

    private readonly AuthdocApiFactory _factory;

    public DeleteAccountTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DeleteMe_WithCorrectPassword_Returns204AndDeletesTheAccount()
    {
        // Arrange
        var (client, user) = await _factory.CreateUserClientAsync("delete-me@example.com");

        // Act
        var response = await DeleteMeAsync(client, new { password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var adminClient = await _factory.CreateAdminClientAsync();
        var getResponse = await adminClient.GetAsync($"/api/users/{user.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteMe_WithCorrectPassword_DeletesTheRefreshCookie()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("delete-me-cookie@example.com");

        // Act
        var response = await DeleteMeAsync(client, new { password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var deleted = response.RefreshCookieHeader();
        Assert.NotNull(deleted);
        Assert.Contains("expires=Thu, 01 Jan 1970", deleted);
    }

    [Fact]
    public async Task DeleteMe_WithWrongPassword_KeepsTheRefreshCookie()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("delete-me-cookie-kept@example.com");

        // Act
        var response = await DeleteMeAsync(client, new { password = "wrong-password" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.RefreshCookieHeader());
    }

    [Fact]
    public async Task DeleteMe_WithDocumentFiles_Returns204AndDeletesTheFiles()
    {
        // Arrange
        var (client, user) = await _factory.CreateUserClientAsync("delete-me-files@example.com");
        var document = await client.CreateDocumentAsync();
        var filePath = await client.UploadFileAsync(user, document);

        // Act
        var response = await DeleteMeAsync(client, new { password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(_factory.FileStorage.Find(filePath));
    }

    [Fact]
    public async Task DeleteMe_WithCorrectPassword_EndsEverySession()
    {
        // Arrange
        var email = "delete-me-sessions@example.com";
        var (client, _) = await _factory.CreateUserClientAsync(email);
        var otherDevice = _factory.CreateClient();
        var otherLogin = await otherDevice.LoginAsync(email, Password);

        // Act
        var response = await DeleteMeAsync(client, new { password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var meResponse = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, meResponse.StatusCode);
        var refreshResponse = await otherDevice.PostWithRefreshCookieAsync("/api/auth/refresh", otherLogin.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshResponse.StatusCode);
        var loginResponse = await otherDevice.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Unauthorized, loginResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteMe_WithoutPassword_Returns400CurrentPasswordRequired()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("delete-me-no-password-sent@example.com");

        // Act
        var response = await DeleteMeAsync(client, new { });

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, ApiErrors.CurrentPasswordRequired.Code);
    }

    [Fact]
    public async Task DeleteMe_WithWrongPassword_Returns400CurrentPasswordIncorrectAndKeepsTheAccount()
    {
        // Arrange
        var (client, _) = await _factory.CreateUserClientAsync("delete-me-wrong-password@example.com");

        // Act
        var response = await DeleteMeAsync(client, new { password = "wrong-password" });

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, ApiErrors.CurrentPasswordIncorrect.Code);
        var meResponse = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteMe_WithOnlyTheEmailOnAPasswordAccount_Returns400CurrentPasswordRequired()
    {
        // Arrange
        // An account with a password must prove the password; the email alone is not enough.
        var email = "delete-me-email-only@example.com";
        var (client, _) = await _factory.CreateUserClientAsync(email);

        // Act
        var response = await DeleteMeAsync(client, new { email });

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, ApiErrors.CurrentPasswordRequired.Code);
    }

    [Fact]
    public async Task DeleteMe_AsTheLastAdmin_Returns409LastAdmin()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();

        // Act
        var response = await DeleteMeAsync(adminClient, new { password = AuthdocApiFactory.AdminPassword });

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.Conflict, ApiErrors.LastAdmin.Code);
    }

    [Fact]
    public async Task DeleteMe_WithoutToken_Returns401Unauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await DeleteMeAsync(client, new { password = Password });

        // Assert
        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, ApiErrors.Unauthorized.Code);
    }

    private static Task<HttpResponseMessage> DeleteMeAsync(HttpClient client, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, "/api/auth/me")
        {
            Content = JsonContent.Create(body)
        };
        return client.SendAsync(request);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal(code, error!.Code);
    }
}
