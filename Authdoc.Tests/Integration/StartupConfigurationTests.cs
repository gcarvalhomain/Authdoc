using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Authdoc.Tests.Integration;

public class StartupConfigurationTests
{
    [Fact]
    public void Startup_WithShortJwtKey_FailsWithClearMessage()
    {
        // Arrange
        using var baseFactory = new AuthdocApiFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.UseSetting("Jwt:Key", "key-with-less-than-32-bytes"));

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        // Assert
        Assert.Contains("at least 32 bytes", exception.Message);
    }

    [Fact]
    public async Task Start_NotConfigured_RedirectsToUnavailable()
    {
        // Arrange
        // Like production before the admin's Entra setup: no Microsoft settings at all.
        using var baseFactory = new AuthdocApiFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:Microsoft:ClientId", "");
            builder.UseSetting("Authentication:Microsoft:ClientSecret", "");
            builder.UseSetting("Authentication:Microsoft:RedirectUri", "");
        });
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        var response = await client.GetAsync("/api/auth/microsoft/start");

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sign-in/microsoft#error=unavailable", response.Headers.Location!.OriginalString);
    }
}
