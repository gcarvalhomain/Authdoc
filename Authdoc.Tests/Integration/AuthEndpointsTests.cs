using System.Net;
using System.Net.Http.Json;
using System.Text;
using Authdoc.Application.DTOs;
using Authdoc.Responses;

namespace Authdoc.Tests.Integration;

public class AuthEndpointsTests : IClassFixture<AuthdocApiFactory>
{
    private readonly AuthdocApiFactory _factory;

    public AuthEndpointsTests(AuthdocApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("{\"email\":")]
    [InlineData("{\"email\":\"admin@system.com\"}")]
    public async Task Login_WithUnreadableBody_Returns400InvalidRequest(string body)
    {
        // Arrange
        var client = _factory.CreateClient();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        // Act
        var response = await client.PostAsync("/api/auth/login", content);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("INVALID_REQUEST", error!.Code);
    }

    [Fact]
    public async Task Register_WithUntrimmedUppercaseEmail_StoresNormalizedAndAllowsLogin()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();

        // Act
        var user = await adminClient.RegisterUserAsync("  Normalized@Gmail.com ");
        var login = await _factory.CreateClient().LoginAsync(" NORMALIZED@gmail.com", "senha123");

        // Assert
        Assert.Equal("normalized@gmail.com", user.Email);
        Assert.Equal(user.Id, login.User.Id);
    }

    [Fact]
    public async Task Register_WithSpacesAroundName_SavesTrimmedName()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            name = "  Trimmed Name  ",
            email = "trimmedname@gmail.com",
            password = "senha123",
            confirmationPassword = "senha123"
        });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal("Trimmed Name", user!.Name);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsToken()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var login = await client.LoginAsync(AuthdocApiFactory.AdminEmail, AuthdocApiFactory.AdminPassword);

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(login.Token));
        Assert.Equal("Admin", login.User.Role);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokenThatExpiresIn15Minutes()
    {
        // Arrange
        var client = _factory.CreateClient();
        var before = DateTime.UtcNow;

        // Act
        var login = await client.LoginAsync(AuthdocApiFactory.AdminEmail, AuthdocApiFactory.AdminPassword);

        // Assert
        // A short token limits how long a stolen token works; the web app renews it on its own.
        var lifetime = login.ExpiresAt - before;
        Assert.InRange(lifetime, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401InvalidCredentials()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = AuthdocApiFactory.AdminEmail, password = "wrong-password" });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("INVALID_CREDENTIALS", error!.Code);
    }

    [Fact]
    public async Task Login_WithTooLongPassword_Returns401InvalidCredentials()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = AuthdocApiFactory.AdminEmail, password = new string('a', 129) });

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("INVALID_CREDENTIALS", error!.Code);
    }

    [Fact]
    public async Task Login_WithPasswordAtMaxLength_ReturnsToken()
    {
        // Arrange
        var password = new string('a', 128);
        var adminClient = await _factory.CreateAdminClientAsync();
        await adminClient.RegisterUserAsync("login-max-length@gmail.com", password);

        // Act
        var login = await _factory.CreateClient().LoginAsync("login-max-length@gmail.com", password);

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(login.Token));
    }

    [Fact]
    public async Task Me_WithoutToken_Returns401Unauthorized()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/api/auth/me");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("UNAUTHORIZED", error!.Code);
    }

    [Fact]
    public async Task Me_WithAdminToken_ReturnsRole()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();

        // Act
        var me = await adminClient.GetFromJsonAsync<UserResponse>("/api/auth/me");

        // Assert
        Assert.Equal(AuthdocApiFactory.AdminEmail, me!.Email);
        Assert.Equal("Admin", me.Role);
    }

    [Fact]
    public async Task Me_AfterNameChange_ReturnsCurrentDataFromDatabase()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var (userClient, user) = await _factory.CreateUserClientAsync("me-current@gmail.com");
        await adminClient.PutAsJsonAsync($"/api/users/{user.Id}",
            new { name = "New Name", email = "me-current@gmail.com" });

        // Act
        var response = await userClient.GetAsync("/api/auth/me");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal(user.Id, me!.Id);
        Assert.Equal("New Name", me.Name);
        Assert.Equal(user.CreatedAt, me.CreatedAt);
    }

    [Fact]
    public async Task Register_WithExistingEmail_Returns409EmailAlreadyInUse()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        await adminClient.RegisterUserAsync("duplicated@gmail.com");

        // Act
        var response = await adminClient.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Other User",
            email = "duplicated@gmail.com",
            password = "senha123",
            confirmationPassword = "senha123"
        });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("EMAIL_ALREADY_IN_USE", error!.Code);
    }

    [Fact]
    public async Task Register_WithSevenCharacterPassword_Returns400PasswordTooShort()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();

        // Act
        var response = await adminClient.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Short Password",
            email = "shortpassword@gmail.com",
            password = "senha12",
            confirmationPassword = "senha12"
        });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("PASSWORD_TOO_SHORT", error!.Code);
    }

    [Fact]
    public async Task Register_WithTooLongPassword_Returns400PasswordTooLong()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var longPassword = new string('a', 129);

        // Act
        var response = await adminClient.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Long Password",
            email = "longpassword@gmail.com",
            password = longPassword,
            confirmationPassword = longPassword
        });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("PASSWORD_TOO_LONG", error!.Code);
    }

    [Fact]
    public async Task Register_WithPasswordAtMaxLength_Returns201()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();
        var maxPassword = new string('a', 128);

        // Act
        var response = await adminClient.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Max Password",
            email = "maxpassword@gmail.com",
            password = maxPassword,
            confirmationPassword = maxPassword
        });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithOnlySpacesPassword_Returns400PasswordRequired()
    {
        // Arrange
        var adminClient = await _factory.CreateAdminClientAsync();

        // Act
        var response = await adminClient.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Blank Password",
            email = "blankpassword@gmail.com",
            password = "        ",
            confirmationPassword = "        "
        });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.Equal("PASSWORD_REQUIRED", error!.Code);
    }

    [Fact]
    public async Task Register_WithoutToken_Returns201WithUserRole()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Public User",
            email = "publicsignup@gmail.com",
            password = "senha123",
            confirmationPassword = "senha123"
        });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal("publicsignup@gmail.com", user!.Email);
        Assert.Equal("User", user.Role);
        Assert.Equal($"/api/users/{user.Id}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Register_WithAdminRoleInBody_CreatesUserWithUserRole()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Wants Admin",
            email = "wantsadmin@gmail.com",
            password = "senha123",
            confirmationPassword = "senha123",
            role = "Admin"
        });

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal("User", user!.Role);
    }
}
