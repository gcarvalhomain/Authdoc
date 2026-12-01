using Authdoc.Data;
using Authdoc.Identity;
using Authdoc.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Authdoc.Tests.Integration;

public class AuthdocApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@system.com";
    public const string AdminPassword = "Test-Admin-Password-123";

    private readonly string _databaseName = Guid.NewGuid().ToString();

    protected virtual int LoginPermitLimit => 1000;
    protected virtual int RefreshPermitLimit => 1000;
    protected virtual int RegisterPermitLimit => 1000;

    // The file storage of this test server, in memory. Tests read it to check saved files.
    public InMemoryFileStorage FileStorage { get; } = new();

    // The "Microsoft" of this test server. A test sets NextIdentity to choose who signs in.
    public FakeMicrosoftIdentityClient MicrosoftClient { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // The API needs a file storage setting to start; the storage itself is replaced below.
        builder.UseSetting("ConnectionStrings:FileStorage", "UseDevelopmentStorage=true");
        builder.UseSetting("Jwt:Key", "integration-tests-signing-key-with-at-least-32-bytes");
        builder.UseSetting("SeedData:AdminPassword", AdminPassword);
        builder.UseSetting("RateLimiting:LoginPermitLimit", LoginPermitLimit.ToString());
        builder.UseSetting("RateLimiting:RefreshPermitLimit", RefreshPermitLimit.ToString());
        builder.UseSetting("RateLimiting:RegisterPermitLimit", RegisterPermitLimit.ToString());
        // Test values: they turn Sign in with Microsoft on; the client itself is the fake below.
        builder.UseSetting("Authentication:Microsoft:ClientId", "test-client-id");
        builder.UseSetting("Authentication:Microsoft:ClientSecret", "test-client-secret");
        builder.UseSetting("Authentication:Microsoft:RedirectUri", "http://localhost/api/auth/microsoft/callback");

        builder.ConfigureServices(services =>
        {
            var sqlServerRegistrations = services
                .Where(service =>
                    service.ServiceType == typeof(DbContextOptions<ManagerDbContext>) ||
                    service.ServiceType == typeof(IDbContextOptionsConfiguration<ManagerDbContext>))
                .ToList();

            foreach (var registration in sqlServerRegistrations)
            {
                services.Remove(registration);
            }

            services.AddDbContext<ManagerDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));

            services.RemoveAll<IFileStorage>();
            services.AddSingleton<IFileStorage>(FileStorage);

            services.RemoveAll<IMicrosoftIdentityClient>();
            services.AddSingleton<IMicrosoftIdentityClient>(MicrosoftClient);
        });
    }
}

public class RateLimitedApiFactory : AuthdocApiFactory
{
    protected override int LoginPermitLimit => 5;
    protected override int RefreshPermitLimit => 5;
    protected override int RegisterPermitLimit => 5;
}

// A fake built frontend in a temporary wwwroot, as the pipeline creates it in production.
public class FrontendApiFactory : AuthdocApiFactory
{
    public const string IndexHtml = "<!doctype html><title>Authdoc test frontend</title>";
    public const string AssetPath = "/assets/index-abc123.js";

    private readonly string _webRoot = Path.Combine(Path.GetTempPath(), "authdoc-wwwroot-" + Guid.NewGuid());

    public FrontendApiFactory()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), IndexHtml);
        File.WriteAllText(Path.Combine(_webRoot, "assets", "index-abc123.js"), "console.log('test')");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseWebRoot(_webRoot);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_webRoot))
        {
            Directory.Delete(_webRoot, recursive: true);
        }
    }
}

// The same limits, with the X-Forwarded-For support turned off, as in development.
public class RateLimitedWithoutProxyApiFactory : RateLimitedApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("FORWARDEDHEADERS_ENABLED", "false");
    }
}
