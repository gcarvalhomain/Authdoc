using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Authdoc.Application.Services;
using Authdoc.Data;
using Scalar.AspNetCore;
using Authdoc.Endpoints;
using Authdoc.Identity;
using Authdoc.Models.Entities;
using Authdoc.Responses;
using Authdoc.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<MicrosoftSignInService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddDbContext<ManagerDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"), sql =>
        sql.EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null)));
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey))
{
    throw new InvalidOperationException("Jwt:Key is not configured. See the 'JWT signing key' section in docs/development.md.");
}

if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException("Jwt:Key must have at least 32 bytes. See the 'JWT signing key' section in docs/development.md.");
}

if (!int.TryParse(builder.Configuration["Jwt:ExpirationInMinutes"], out var jwtExpiration) || jwtExpiration <= 0)
{
    throw new InvalidOperationException("Jwt:ExpirationInMinutes must be a positive number.");
}

// Document files go to Azure Blob Storage (Azurite in development, see appsettings.Development.json).
var fileStorageConnection = builder.Configuration.GetConnectionString("FileStorage");
if (string.IsNullOrWhiteSpace(fileStorageConnection))
{
    throw new InvalidOperationException("ConnectionStrings:FileStorage is not configured. See the 'File storage' section in docs/development.md.");
}

var fileStorageContainer = builder.Configuration.GetValue("FileStorage:ContainerName", "documents")!;
builder.Services.AddSingleton<IFileStorage>(new BlobFileStorage(fileStorageConnection, fileStorageContainer));

// Sign in with Microsoft. Without its settings the API still starts and the feature is off.
// Nothing here calls Microsoft at start-up: the signing keys are read on the first sign-in.
builder.Services.Configure<MicrosoftSignInOptions>(builder.Configuration.GetSection(MicrosoftSignInOptions.SectionName));
builder.Services.AddSingleton<IConfigurationManager<OpenIdConnectConfiguration>>(services =>
    new ConfigurationManager<OpenIdConnectConfiguration>(
        services.GetRequiredService<IOptions<MicrosoftSignInOptions>>().Value.MetadataAddress,
        new OpenIdConnectConfigurationRetriever(),
        new HttpDocumentRetriever()));
builder.Services.AddSingleton<MicrosoftIdTokenValidator>();
builder.Services.AddHttpClient<IMicrosoftIdentityClient, MicrosoftIdentityClient>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
        options.Events = new JwtBearerEvents
        {
            // The signature is valid; now check the token against the database.
            // A deleted user or a changed role fails here, and OnChallenge answers 401.
            OnTokenValidated = async context =>
            {
                var userId = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                var role = context.Principal?.FindFirst(ClaimTypes.Role)?.Value;
                var securityStamp = context.Principal?.FindFirst(AuthService.SecurityStampClaimType)?.Value; // It reads the stamp that the token carries.
                var userService = context.HttpContext.RequestServices.GetRequiredService<UserService>();

                if (!Guid.TryParse(userId, out var id) || !await userService.IsTokenStillValidAsync(id, role, securityStamp))
                {
                    context.Fail("The user of this token was deleted, has another role or changed the password.");
                }
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(ApiErrors.Unauthorized);
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(ApiErrors.Forbidden);
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Admin", policy =>
        policy.RequireRole("Admin"));
});

var loginPermitLimit = builder.Configuration.GetValue("RateLimiting:LoginPermitLimit", 5);
var refreshPermitLimit = builder.Configuration.GetValue("RateLimiting:RefreshPermitLimit", 30);
var registerPermitLimit = builder.Configuration.GetValue("RateLimiting:RegisterPermitLimit", 5);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("login", httpContext => LimitPerMinuteByIp(httpContext, loginPermitLimit));
    options.AddPolicy("refresh", httpContext => LimitPerMinuteByIp(httpContext, refreshPermitLimit));
    options.AddPolicy("register", httpContext => LimitPerMinuteByIp(httpContext, registerPermitLimit));

    options.OnRejected = async (context, cancellationToken) =>
    {
        await context.HttpContext.Response.WriteAsJsonAsync(
            ApiErrors.TooManyRequests, cancellationToken);
    };
});

// The browser uses only HTTPS for this site for one year after a visit.
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

// Compression is on for HTTPS too (it is off by default), but only the web app files use it.
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ManagerDbContext>();
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
    var adminPassword = app.Configuration["SeedData:AdminPassword"];
    await DbInitializer.SeedAdminAsync(dbContext, passwordHasher, adminPassword);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}
else
{
    // Not in development, where the API runs on http://localhost.
    app.UseHsts();
}
app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseHttpsRedirection();

// In production the pipeline copies the built React app (frontend/dist) to wwwroot,
// so the API and the frontend share one address and need no CORS.
// In development the folder is empty and Vite serves the frontend.
var frontendFiles = new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        // Vite puts a hash in every file name under /assets, so a new deploy means a new name.
        // Those files can stay in the browser cache. Everything else, like index.html, is
        // checked again on every load, so a deploy is seen at once.
        context.Context.Response.Headers.CacheControl =
            context.Context.Request.Path.StartsWithSegments("/assets")
                ? "public, max-age=31536000, immutable"
                : "no-cache";
    }
};

// The web app files (JavaScript, CSS, index.html) are compressed, which makes them several times smaller.
// /api responses are not: they can carry tokens and personal data, and compressing a secret
// over HTTPS opens the door to the BREACH attack. They are small JSON anyway.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    frontend => frontend.UseResponseCompression());
app.UseStaticFiles(frontendFiles);

app.UseAuthentication();
app.UseAuthorization();

app.UseRateLimiter();
app.MapDocumentEndpoints();
app.MapAuthEndpoints();
app.MapMicrosoftSignInEndpoints();
app.MapUserEndpoints();

// A route that the API does not know, like /documents, belongs to React Router, so it gets index.html.
// An unknown /api route still returns 404, so an API client never gets a web page by mistake.
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html", frontendFiles);

app.Run();

static RateLimitPartition<string> LimitPerMinuteByIp(HttpContext httpContext, int permitLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });

public partial class Program { }