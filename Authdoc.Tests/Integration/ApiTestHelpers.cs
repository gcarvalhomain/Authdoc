using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Authdoc.Application.DTOs;

namespace Authdoc.Tests.Integration;

public static class ApiTestHelpers
{
    public static async Task<LoginResponse> LoginAsync(this HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();

        return await response.ReadSessionAsync();
    }

    // The session of a sign-in or refresh answer. The refresh token is not in the JSON,
    // so it is read from the cookie the answer sets, as a browser would keep it.
    public static async Task<LoginResponse> ReadSessionAsync(this HttpResponseMessage response)
    {
        var session = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        return session with { RefreshToken = response.RefreshCookieValue()! };
    }

    // The value of the refresh token cookie the response sets, or null when it sets none.
    public static string? RefreshCookieValue(this HttpResponseMessage response)
    {
        var header = response.RefreshCookieHeader();
        if (header is null)
        {
            return null;
        }

        var value = header["authdoc_refresh=".Length..].Split(';')[0];
        return Uri.UnescapeDataString(value);
    }

    public static async Task<HttpClient> CreateAdminClientAsync(this AuthdocApiFactory factory)
    {
        var client = factory.CreateClient();
        var login = await client.LoginAsync(AuthdocApiFactory.AdminEmail, AuthdocApiFactory.AdminPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);

        return client;
    }

    public static async Task<(HttpClient Client, UserResponse User)> CreateUserClientAsync(this AuthdocApiFactory factory, string email)
    {
        const string password = "Test-User-Password-123";

        var adminClient = await factory.CreateAdminClientAsync();
        var user = await adminClient.RegisterUserAsync(email, password);

        var client = factory.CreateClient();
        var login = await client.LoginAsync(email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);

        return (client, user);
    }

    public static async Task<DocumentResponse> CreateDocumentAsync(this HttpClient client, string name = "My passport")
    {
        var response = await client.PostAsJsonAsync("/api/documents", new
        {
            country = "BR",
            type = "PASSPORT",
            name,
            number = "FZ123456",
            issuedAt = "2024-01-10",
            expiresAt = "2034-01-10"
        });
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<DocumentResponse>())!;
    }

    // Uploads a small PDF to the document and returns its path in the file storage.
    public static async Task<string> UploadFileAsync(this HttpClient client, UserResponse owner, DocumentResponse document)
    {
        var file = new ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\nfake test pdf"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var response = await client.PutAsync($"/api/documents/{document.Id}/file",
            new MultipartFormDataContent { { file, "file", "scan.pdf" } });
        response.EnsureSuccessStatusCode();

        return $"{owner.Id}/{document.Id}";
    }

    public static async Task<UserResponse> RegisterUserAsync(this HttpClient adminClient, string email, string password = "senha123")
    {
        var response = await adminClient.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Test User",
            email,
            password,
            confirmationPassword = password
        });
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    // A POST with the refresh token in the cookie, as a browser sends it. Refresh and logout read only the cookie.
    public static Task<HttpResponseMessage> PostWithRefreshCookieAsync(this HttpClient client, string path, string refreshToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Cookie", $"authdoc_refresh={Uri.EscapeDataString(refreshToken)}");
        return client.SendAsync(request);
    }

    // A session answer must not carry the refresh token in its JSON: only the HttpOnly cookie does.
    // Its expiry time stays, so a client knows how long the session lasts.
    public static async Task AssertNoRefreshTokenInJsonAsync(this HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.TryGetProperty("refreshToken", out _));
        Assert.True(json.RootElement.TryGetProperty("refreshTokenExpiresAt", out _));
    }

    // The Set-Cookie header of the refresh token cookie, or null when the response has none.
    public static string? RefreshCookieHeader(this HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(cookie => cookie.StartsWith("authdoc_refresh="))
            : null;
    }

    // Checks that the response sets the refresh token cookie with the given value and the safe options.
    public static void AssertRefreshCookie(this HttpResponseMessage response, string expectedToken)
    {
        var header = response.RefreshCookieHeader();
        Assert.NotNull(header);
        Assert.StartsWith($"authdoc_refresh={Uri.EscapeDataString(expectedToken)};", header);
        var options = header.ToLowerInvariant();
        Assert.Contains("httponly", options);
        Assert.Contains("secure", options);
        Assert.Contains("samesite=strict", options);
        Assert.Contains("path=/api/auth", options);
        Assert.Contains("expires=", options);
    }
}
