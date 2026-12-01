using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Authdoc.Application.Services;
using Authdoc.Data;
using Authdoc.Identity;
using Authdoc.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Authdoc.Tests;

public class MicrosoftSignInServiceTests
{
    private const string ResultPrefix = "/sign-in/microsoft#result=";
    private const string Password = "senha123";
    private const string WorkTenantId = "11111111-2222-3333-4444-555555555555";

    private readonly ManagerDbContext _context;
    private readonly FakeMicrosoftIdentityClient _microsoft = new();
    private readonly MicrosoftSignInService _service;
    private string? _browser; // The browser binding (cookie value) of this test's browser.

    public MicrosoftSignInServiceTests()
    {
        _context = CreateContext();
        _service = CreateService(_context, _microsoft, configured: true);
    }

    // Two contexts with the same database name act like two requests.
    private static ManagerDbContext CreateContext(string? databaseName = null, params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<ManagerDbContext>()
            .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString())
            .AddInterceptors(interceptors)
            .Options;

        return new ManagerDbContext(options);
    }

    // Plays "another request" that deletes the expired attempts just before this context saves.
    private sealed class OtherRequestRemovesExpiredAttemptsFirst(string databaseName) : SaveChangesInterceptor
    {
        private bool _done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var deletesAttempts = eventData.Context!.ChangeTracker.Entries<MicrosoftSignIn>().Any(entry => entry.State == EntityState.Deleted);
            if (!_done && deletesAttempts)
            {
                _done = true;
                using var otherRequest = CreateContext(databaseName);
                otherRequest.MicrosoftSignIns.RemoveRange(otherRequest.MicrosoftSignIns.Where(attempt => attempt.ExpiresAt <= DateTime.UtcNow));
                await otherRequest.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }

    private static MicrosoftSignInService CreateService(ManagerDbContext context, FakeMicrosoftIdentityClient microsoft, bool configured)
    {
        var jwt = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "a-test-signing-key-with-at-least-32-bytes",
                ["Jwt:Issuer"] = "Authdoc",
                ["Jwt:Audience"] = "Users",
                ["Jwt:ExpirationInMinutes"] = "60"
            })
            .Build();
        var hasher = new PasswordHasher<User>();
        var authService = new AuthService(context, hasher, jwt, NullLogger<AuthService>.Instance);
        var options = Options.Create(configured
            ? new MicrosoftSignInOptions { ClientId = "client-id", ClientSecret = "client-secret", RedirectUri = "http://localhost/api/auth/microsoft/callback" }
            : new MicrosoftSignInOptions());

        return new MicrosoftSignInService(context, microsoft, options, authService, hasher, NullLogger<MicrosoftSignInService>.Instance);
    }

    private static MicrosoftIdentity PersonalIdentity(string email, string objectId = "object-1", string? name = "Maria Silva")
    {
        return new MicrosoftIdentity(MicrosoftIdTokenValidator.PersonalAccountsTenantId, objectId, email, EmailVerified: true, name);
    }

    private async Task<User> AddPasswordUserAsync(string email)
    {
        var user = new User { Name = "Password user", Email = email };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password);
        _context.Users.Add(user);
        await _context.SaveChangesAsync();
        return user;
    }

    // Start → Microsoft → callback, with the identity that Microsoft returns.
    private async Task<string> SignInAtMicrosoftAsync(MicrosoftIdentity? identity)
    {
        var state = await StartAndReadStateAsync();
        _microsoft.NextIdentity = identity;
        return await _service.CompleteAsync("authorization-code", state, error: null, _browser);
    }

    // Acts like the browser: keeps the binding (the cookie) that the last start gave it.
    private async Task<string> StartAndReadStateAsync()
    {
        var start = await _service.StartAsync(_browser);
        _browser = start!.BrowserBinding;
        return QueryHelpers.ParseQuery(start.AuthorizeUrl.Query)["state"].ToString();
    }

    private static string ResultOf(string target)
    {
        Assert.StartsWith(ResultPrefix, target);
        return target[ResultPrefix.Length..];
    }

    [Fact]
    public async Task StartAsync_NotConfigured_ReturnsNull()
    {
        // Arrange
        using var context = CreateContext();
        var service = CreateService(context, new FakeMicrosoftIdentityClient(), configured: false);

        // Act
        var url = await service.StartAsync(currentBrowserBinding: null);

        // Assert
        Assert.Null(url);
        Assert.Empty(context.MicrosoftSignIns);
    }

    [Fact]
    public async Task StartAsync_Configured_SavesAttemptWithHashedStateAndS256Challenge()
    {
        // Act
        var state = await StartAndReadStateAsync();

        // Assert
        var attempt = Assert.Single(_context.MicrosoftSignIns);
        Assert.NotEqual(state, attempt.StateHash);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state))), attempt.StateHash);
        var expectedChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(attempt.CodeVerifier)));
        Assert.Equal(expectedChallenge, _microsoft.LastCodeChallenge);
        Assert.Equal(attempt.CreatedAt.AddMinutes(10), attempt.ExpiresAt);
    }

    [Fact]
    public async Task StartAsync_Configured_SavesOnlyTheHashOfTheBrowserBinding()
    {
        // Act
        var start = await _service.StartAsync(currentBrowserBinding: null);

        // Assert
        var attempt = Assert.Single(_context.MicrosoftSignIns);
        Assert.False(string.IsNullOrEmpty(start!.BrowserBinding));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(start.BrowserBinding))), attempt.BrowserBindingHash);
    }

    [Fact]
    public async Task StartAsync_BrowserAlreadyHasABinding_ReusesIt()
    {
        // Arrange
        // A double click: the second start must not leave the browser with a cookie of another attempt.
        var first = await _service.StartAsync(currentBrowserBinding: null);

        // Act
        var second = await _service.StartAsync(first!.BrowserBinding);

        // Assert
        Assert.Equal(first.BrowserBinding, second!.BrowserBinding);
    }

    [Fact]
    public async Task CompleteAsync_OtherBrowser_RedirectsToFailedAndKeepsTheAttempt()
    {
        // Arrange
        // Login CSRF: an attacker starts with their own Microsoft account and sends the callback link to a victim.
        var state = await StartAndReadStateAsync();
        _microsoft.NextIdentity = PersonalIdentity("attacker@outlook.com");

        // Act
        var target = await _service.CompleteAsync("authorization-code", state, error: null, browserBinding: "binding-of-the-victim");

        // Assert
        Assert.Equal("/sign-in/microsoft#error=failed", target);
        Assert.Empty(_context.Users);
        Assert.Null(Assert.Single(_context.MicrosoftSignIns).UsedAt);
    }

    [Fact]
    public async Task CompleteAsync_NoBrowserBinding_RedirectsToFailed()
    {
        // Arrange
        var state = await StartAndReadStateAsync();
        _microsoft.NextIdentity = PersonalIdentity("no-cookie@outlook.com");

        // Act
        var target = await _service.CompleteAsync("authorization-code", state, error: null, browserBinding: null);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=failed", target);
    }

    [Fact]
    public async Task ExchangeAsync_OtherBrowser_IsInvalid()
    {
        // Arrange
        // The attacker stops at "#result=..." and sends that link instead.
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("result-attacker@outlook.com")));

        // Act
        var exchange = await _service.ExchangeAsync(result, "binding-of-the-victim");

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.Invalid, exchange.Status);
        Assert.Equal(MicrosoftExchangeStatus.SignedIn, (await _service.ExchangeAsync(result, _browser)).Status);
    }

    [Fact]
    public async Task LinkAsync_OtherBrowser_IsInvalid()
    {
        // Arrange
        await AddPasswordUserAsync("link-other-browser@outlook.com");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("link-other-browser@outlook.com")));

        // Act
        var link = await _service.LinkAsync(result, Password, "binding-of-another-browser");

        // Assert
        Assert.Equal(MicrosoftLinkStatus.Invalid, link.Status);
        Assert.Empty(_context.ExternalLogins);
    }

    [Fact]
    public async Task StartAsync_AnotherRequestRemovedTheExpiredAttemptsFirst_StillStarts()
    {
        // Arrange
        // A double click on the button: two starts clean the same expired rows at the same moment.
        var databaseName = Guid.NewGuid().ToString();
        using (var setup = CreateContext(databaseName))
        {
            setup.MicrosoftSignIns.Add(new MicrosoftSignIn
            {
                StateHash = "old",
                Nonce = "n",
                CodeVerifier = "v",
                CreatedAt = DateTime.UtcNow.AddHours(-2),
                ExpiresAt = DateTime.UtcNow.AddHours(-1)
            });
            await setup.SaveChangesAsync();
        }

        using var context = CreateContext(databaseName, new OtherRequestRemovesExpiredAttemptsFirst(databaseName));
        var service = CreateService(context, new FakeMicrosoftIdentityClient(), configured: true);

        // Act
        var start = await service.StartAsync(currentBrowserBinding: null);

        // Assert
        Assert.NotNull(start);
        using var check = CreateContext(databaseName);
        Assert.NotEqual("old", Assert.Single(check.MicrosoftSignIns).StateHash);
    }

    [Fact]
    public async Task StartAsync_ExpiredAttemptsExist_RemovesThem()
    {
        // Arrange
        _context.MicrosoftSignIns.Add(new MicrosoftSignIn
        {
            StateHash = "old",
            Nonce = "n",
            CodeVerifier = "v",
            CreatedAt = DateTime.UtcNow.AddHours(-2),
            ExpiresAt = DateTime.UtcNow.AddHours(-1)
        });
        await _context.SaveChangesAsync();

        // Act
        await _service.StartAsync(currentBrowserBinding: null);

        // Assert
        Assert.DoesNotContain(_context.MicrosoftSignIns, attempt => attempt.StateHash == "old");
    }

    [Fact]
    public async Task CompleteAsync_NewIdentityNewEmail_CreatesUserWithoutPasswordAndRedirectsWithResult()
    {
        // Act
        var target = await SignInAtMicrosoftAsync(PersonalIdentity("new-person@outlook.com"));
        var exchange = await _service.ExchangeAsync(ResultOf(target), _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.SignedIn, exchange.Status);
        var user = await _context.Users.Include(u => u.ExternalLogins).SingleAsync(u => u.Email == "new-person@outlook.com");
        Assert.Null(user.PasswordHash);
        Assert.Equal("Maria Silva", user.Name);
        Assert.Equal(UserRole.User, user.Role);
        var login = Assert.Single(user.ExternalLogins);
        Assert.Equal(ExternalLogin.MicrosoftProvider, login.Provider);
        Assert.Equal($"{MicrosoftIdTokenValidator.PersonalAccountsTenantId}:object-1", login.ProviderKey);
        Assert.Equal(user.Id, exchange.Session!.User.Id);
        Assert.True(exchange.Session.User.MicrosoftConnected);
        Assert.False(exchange.Session.User.HasPassword);
    }

    [Fact]
    public async Task CompleteAsync_NewIdentityWithoutName_UsesThePartBeforeTheAt()
    {
        // Act
        await SignInAtMicrosoftAsync(PersonalIdentity("no-name@outlook.com", name: "  "));

        // Assert
        var user = await _context.Users.SingleAsync(u => u.Email == "no-name@outlook.com");
        Assert.Equal("no-name", user.Name);
    }

    [Fact]
    public async Task CompleteAsync_LinkedIdentity_SignsInSameUser()
    {
        // Arrange
        var first = await SignInAtMicrosoftAsync(PersonalIdentity("linked@outlook.com"));
        var firstSession = await _service.ExchangeAsync(ResultOf(first), _browser);

        // Act
        // The email changed at Microsoft, but the identity (tid + oid) is the same.
        var second = await SignInAtMicrosoftAsync(PersonalIdentity("changed@outlook.com"));
        var secondSession = await _service.ExchangeAsync(ResultOf(second), _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.SignedIn, secondSession.Status);
        Assert.Equal(firstSession.Session!.User.Id, secondSession.Session!.User.Id);
        Assert.Equal(1, await _context.Users.CountAsync());
        Assert.Equal("linked@outlook.com", secondSession.Session.User.Email);
    }

    [Fact]
    public async Task CompleteAsync_EmailOfPasswordAccount_RequiresLink()
    {
        // Arrange
        await AddPasswordUserAsync("maria@outlook.com");

        // Act
        var target = await SignInAtMicrosoftAsync(PersonalIdentity("maria@outlook.com"));
        var exchange = await _service.ExchangeAsync(ResultOf(target), _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.LinkRequired, exchange.Status);
        Assert.Equal("maria@outlook.com", exchange.Email);
        Assert.Null(exchange.Session);
        Assert.Empty(_context.ExternalLogins);
        Assert.Equal(1, await _context.Users.CountAsync());
    }

    [Fact]
    public async Task CompleteAsync_EmailDiffersInCase_RequiresLink()
    {
        // Arrange
        await AddPasswordUserAsync("maria-case@outlook.com");

        // Act
        var target = await SignInAtMicrosoftAsync(PersonalIdentity("Maria-Case@Outlook.com"));
        var exchange = await _service.ExchangeAsync(ResultOf(target), _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.LinkRequired, exchange.Status);
        Assert.Equal(1, await _context.Users.CountAsync());
    }

    [Fact]
    public async Task CompleteAsync_UnverifiedEmail_RedirectsToEmailNotVerified()
    {
        // Arrange
        var identity = new MicrosoftIdentity(WorkTenantId, "object-2", "someone@company.com", EmailVerified: false, "Someone");

        // Act
        var target = await SignInAtMicrosoftAsync(identity);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=email_not_verified", target);
        Assert.Empty(_context.Users);
    }

    [Fact]
    public async Task CompleteAsync_NoEmail_RedirectsToEmailNotVerified()
    {
        // Arrange
        var identity = new MicrosoftIdentity(WorkTenantId, "object-3", null, EmailVerified: false, "Someone");

        // Act
        var target = await SignInAtMicrosoftAsync(identity);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=email_not_verified", target);
    }

    [Fact]
    public async Task CompleteAsync_AccessDenied_RedirectsToCancelled()
    {
        // Arrange
        var state = await StartAndReadStateAsync();

        // Act
        var target = await _service.CompleteAsync(code: null, state, error: "access_denied", _browser);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=cancelled", target);
        Assert.NotNull(Assert.Single(_context.MicrosoftSignIns).UsedAt);
    }

    [Fact]
    public async Task CompleteAsync_OtherMicrosoftError_RedirectsToFailed()
    {
        // Arrange
        var state = await StartAndReadStateAsync();

        // Act
        var target = await _service.CompleteAsync(code: null, state, error: "server_error", _browser);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=failed", target);
    }

    [Fact]
    public async Task CompleteAsync_UnknownState_RedirectsToFailed()
    {
        // Arrange
        _microsoft.NextIdentity = PersonalIdentity("unknown-state@outlook.com");

        // Act
        var target = await _service.CompleteAsync("authorization-code", "a-state-nobody-made", error: null, _browser);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=failed", target);
        Assert.Empty(_context.Users);
    }

    [Fact]
    public async Task CompleteAsync_StateUsedTwice_SecondRedirectsToFailed()
    {
        // Arrange
        var state = await StartAndReadStateAsync();
        _microsoft.NextIdentity = PersonalIdentity("twice@outlook.com");
        await _service.CompleteAsync("authorization-code", state, error: null, _browser);

        // Act
        // The person reloads the callback page.
        var second = await _service.CompleteAsync("authorization-code", state, error: null, _browser);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=failed", second);
        Assert.Equal(1, await _context.Users.CountAsync());
    }

    [Fact]
    public async Task CompleteAsync_ExpiredAttempt_RedirectsToFailed()
    {
        // Arrange
        var state = await StartAndReadStateAsync();
        var attempt = Assert.Single(_context.MicrosoftSignIns);
        attempt.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
        await _context.SaveChangesAsync();
        _microsoft.NextIdentity = PersonalIdentity("expired@outlook.com");

        // Act
        var target = await _service.CompleteAsync("authorization-code", state, error: null, _browser);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=failed", target);
        Assert.Empty(_context.Users);
    }

    [Fact]
    public async Task CompleteAsync_MicrosoftRefusesTheCode_RedirectsToFailed()
    {
        // Act
        var target = await SignInAtMicrosoftAsync(identity: null);

        // Assert
        Assert.Equal("/sign-in/microsoft#error=failed", target);
    }

    [Fact]
    public async Task CompleteAsync_ValidState_SendsTheAttemptVerifierAndNonceToMicrosoft()
    {
        // Act
        await SignInAtMicrosoftAsync(PersonalIdentity("pkce@outlook.com"));

        // Assert
        var attempt = Assert.Single(_context.MicrosoftSignIns);
        Assert.Equal(attempt.CodeVerifier, _microsoft.LastCodeVerifier);
        Assert.Equal(attempt.Nonce, _microsoft.LastNonce);
    }

    [Fact]
    public async Task ExchangeAsync_UsedTwice_SecondIsInvalid()
    {
        // Arrange
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("exchange-twice@outlook.com")));
        await _service.ExchangeAsync(result, _browser);

        // Act
        var second = await _service.ExchangeAsync(result, _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.Invalid, second.Status);
        Assert.Null(second.Session);
    }

    [Fact]
    public async Task ExchangeAsync_Expired_IsInvalid()
    {
        // Arrange
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("exchange-expired@outlook.com")));
        var attempt = Assert.Single(_context.MicrosoftSignIns);
        attempt.ResultExpiresAt = DateTime.UtcNow.AddSeconds(-1);
        await _context.SaveChangesAsync();

        // Act
        var exchange = await _service.ExchangeAsync(result, _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.Invalid, exchange.Status);
    }

    [Fact]
    public async Task ExchangeAsync_UnknownResult_IsInvalid()
    {
        // Act
        var exchange = await _service.ExchangeAsync("a-result-nobody-made", _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.Invalid, exchange.Status);
    }

    [Fact]
    public async Task ExchangeAsync_LinkRequired_DoesNotUseTheResult()
    {
        // Arrange
        await AddPasswordUserAsync("link-twice@outlook.com");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("link-twice@outlook.com")));
        await _service.ExchangeAsync(result, _browser);

        // Act
        var second = await _service.ExchangeAsync(result, _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.LinkRequired, second.Status);
    }

    [Fact]
    public async Task LinkAsync_RightPassword_LinksAndSignsIn()
    {
        // Arrange
        var user = await AddPasswordUserAsync("link-right@outlook.com");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("link-right@outlook.com", objectId: "object-link")));

        // Act
        var link = await _service.LinkAsync(result, Password, _browser);

        // Assert
        Assert.Equal(MicrosoftLinkStatus.SignedIn, link.Status);
        Assert.Equal(user.Id, link.Session!.User.Id);
        Assert.True(link.Session.User.MicrosoftConnected);
        var login = Assert.Single(_context.ExternalLogins);
        Assert.Equal(user.Id, login.UserId);
        Assert.Equal($"{MicrosoftIdTokenValidator.PersonalAccountsTenantId}:object-link", login.ProviderKey);
        // The result is used up: it cannot sign in again.
        Assert.Equal(MicrosoftLinkStatus.Invalid, (await _service.LinkAsync(result, Password, _browser)).Status);
    }

    [Fact]
    public async Task LinkAsync_NextMicrosoftSignIn_SignsInWithoutPassword()
    {
        // Arrange
        var user = await AddPasswordUserAsync("link-then-sign-in@outlook.com");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("link-then-sign-in@outlook.com", objectId: "object-next")));
        await _service.LinkAsync(result, Password, _browser);

        // Act
        var next = await SignInAtMicrosoftAsync(PersonalIdentity("link-then-sign-in@outlook.com", objectId: "object-next"));
        var exchange = await _service.ExchangeAsync(ResultOf(next), _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.SignedIn, exchange.Status);
        Assert.Equal(user.Id, exchange.Session!.User.Id);
    }

    [Fact]
    public async Task LinkAsync_WrongPassword_ReturnsInvalidCredentials()
    {
        // Arrange
        await AddPasswordUserAsync("link-wrong@outlook.com");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("link-wrong@outlook.com")));

        // Act
        var link = await _service.LinkAsync(result, "wrong-password", _browser);

        // Assert
        Assert.Equal(MicrosoftLinkStatus.InvalidCredentials, link.Status);
        Assert.Empty(_context.ExternalLogins);
        // The pending link stays: the right password still works.
        Assert.Equal(MicrosoftLinkStatus.SignedIn, (await _service.LinkAsync(result, Password, _browser)).Status);
    }

    [Fact]
    public async Task LinkAsync_FiveWrongPasswords_ThenInvalid()
    {
        // Arrange
        await AddPasswordUserAsync("link-five@outlook.com");
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("link-five@outlook.com")));
        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(MicrosoftLinkStatus.InvalidCredentials, (await _service.LinkAsync(result, "wrong-password", _browser)).Status);
        }

        // Act
        var link = await _service.LinkAsync(result, Password, _browser);

        // Assert
        Assert.Equal(MicrosoftLinkStatus.Invalid, link.Status);
        Assert.Empty(_context.ExternalLogins);
        Assert.Equal(MicrosoftExchangeStatus.Invalid, (await _service.ExchangeAsync(result, _browser)).Status);
    }

    [Fact]
    public async Task ExchangeAsync_AccountAlreadyHasMicrosoft_ReturnsAlreadyLinkedWithoutAskingForThePassword()
    {
        // Arrange
        // The account was made by a personal Microsoft account; now a work account with the same email signs in.
        var first = await SignInAtMicrosoftAsync(PersonalIdentity("two-microsoft@contoso.com", objectId: "personal-object"));
        await _service.ExchangeAsync(ResultOf(first), _browser);
        var workAccount = new MicrosoftIdentity(WorkTenantId, "work-object", "two-microsoft@contoso.com", EmailVerified: true, "Maria");
        var result = ResultOf(await SignInAtMicrosoftAsync(workAccount));

        // Act
        var exchange = await _service.ExchangeAsync(result, _browser);

        // Assert
        Assert.Equal(MicrosoftExchangeStatus.AlreadyLinked, exchange.Status);
        Assert.Null(exchange.Session);
        Assert.Single(_context.ExternalLogins);
    }

    [Fact]
    public async Task LinkAsync_AccountAlreadyHasMicrosoft_ReturnsAlreadyLinked()
    {
        // Arrange
        var user = await AddPasswordUserAsync("already@outlook.com");
        _context.ExternalLogins.Add(new ExternalLogin { UserId = user.Id, Provider = ExternalLogin.MicrosoftProvider, ProviderKey = "another-tenant:another-object" });
        await _context.SaveChangesAsync();
        // Another Microsoft identity with the same email.
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("already@outlook.com", objectId: "object-new")));

        // Act
        var link = await _service.LinkAsync(result, Password, _browser);

        // Assert
        Assert.Equal(MicrosoftLinkStatus.AlreadyLinked, link.Status);
        Assert.Single(_context.ExternalLogins);
    }

    [Fact]
    public async Task LinkAsync_AccountWithoutPassword_ReturnsInvalidCredentials()
    {
        // Arrange
        _context.Users.Add(new User { Name = "No password", Email = "no-password@outlook.com", PasswordHash = null });
        await _context.SaveChangesAsync();
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("no-password@outlook.com")));

        // Act
        var link = await _service.LinkAsync(result, Password, _browser);

        // Assert
        Assert.Equal(MicrosoftLinkStatus.InvalidCredentials, link.Status);
        Assert.Empty(_context.ExternalLogins);
    }

    [Fact]
    public async Task LinkAsync_ResultOfASignIn_IsInvalid()
    {
        // Arrange
        // Case 2: there is nothing to link, so the link route must not accept this result.
        var result = ResultOf(await SignInAtMicrosoftAsync(PersonalIdentity("not-a-link@outlook.com")));

        // Act
        var link = await _service.LinkAsync(result, Password, _browser);

        // Assert
        Assert.Equal(MicrosoftLinkStatus.Invalid, link.Status);
    }
}
