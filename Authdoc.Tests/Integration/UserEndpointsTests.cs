using System.Net;
using System.Net.Http.Json;
using Authdoc.Application.DTOs;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

public class UserEndpointsTests : IClassFixture<AuthdocApiFactory>
{
    private readonly AuthdocApiFactory _factory;

    public UserEndpointsTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task UpdateUser_WithTooLongName_Returns400NameTooLong()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var user = await adminClient.RegisterUserAsync("longname@gmail.com");

        // Act
        var response = await adminClient.PutAsJsonAsync($"/api/users/{user.Id}",
            new { name = new string('a', 101), email = "longname@gmail.com" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("NAME_TOO_LONG", error!.Code);
    }

    [Fact]
    public async Task UpdateUser_WithSpacesAroundName_SavesTrimmedName()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var user = await adminClient.RegisterUserAsync("updatetrimmedname@gmail.com");

        // Act
        var response = await adminClient.PutAsJsonAsync($"/api/users/{user.Id}",
            new { name = "  Updated Name  ", email = "updatetrimmedname@gmail.com" });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal("Updated Name", updated!.Name);
    }

    [Fact]
    public async Task GetUser_WhenUserDoesNotExist_Returns404UserNotFound()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();

        // Act
        var response = await adminClient.GetAsync($"/api/users/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("USER_NOT_FOUND", error!.Code);
    }

    [Fact]
    public async Task UpdateUser_WithInvalidEmail_Returns400EmailInvalid()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var user = await adminClient.RegisterUserAsync("update@gmail.com");

        // Act
        var response = await adminClient.PutAsJsonAsync($"/api/users/{user.Id}",
            new { name = "Test User", email = "abc" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("EMAIL_INVALID", error!.Code);
    }

    [Fact]
    public async Task DeleteUser_WhenDeletingOwnUser_Returns400CannotDeleteOwnUser()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var me = await adminClient.LoginAsync(AuthdocApiFactory.AdminEmail, AuthdocApiFactory.AdminPassword);

        // Act
        var response = await adminClient.DeleteAsync($"/api/users/{me.User.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("CANNOT_DELETE_OWN_USER", error!.Code);
    }

    [Fact]
    public async Task DeleteUser_WhenUserIsNormalUser_Returns204()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var user = await adminClient.RegisterUserAsync("delete@gmail.com");

        // Act
        var response = await adminClient.DeleteAsync($"/api/users/{user.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var getResponse = await adminClient.GetAsync($"/api/users/{user.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteUser_WithDocumentFiles_Returns204AndDeletesTheFiles()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var (userClient, user) = await _factory.CreateUserClientAsync("delete-with-files@example.com");
        var passport = await userClient.CreateDocumentAsync("Passport");
        var license = await userClient.CreateDocumentAsync("Driver license");
        var passportPath = await userClient.UploadFileAsync(user, passport);
        var licensePath = await userClient.UploadFileAsync(user, license);

        // Act
        var response = await adminClient.DeleteAsync($"/api/users/{user.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(_factory.FileStorage.Find(passportPath));
        Assert.Null(_factory.FileStorage.Find(licensePath));
    }

    [Fact]
    public async Task ChangeRole_WithInvalidRole_Returns400RoleInvalid()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var user = await adminClient.RegisterUserAsync("role@gmail.com");

        // Act
        var response = await adminClient.PatchAsJsonAsync($"/api/users/{user.Id}/role", new { role = "SuperAdmin" });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("ROLE_INVALID", error!.Code);
    }

    [Fact]
    public async Task ChangeRole_WhenPromotingUser_Returns200WithUpdatedUser()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var user = await adminClient.RegisterUserAsync("role-promoted-body@gmail.com");

        // Act
        var response = await adminClient.PatchAsJsonAsync($"/api/users/{user.Id}/role", new { role = "Admin" });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updatedUser = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal(user.Id, updatedUser!.Id);
        Assert.Equal("Admin", updatedUser.Role);
    }
}
