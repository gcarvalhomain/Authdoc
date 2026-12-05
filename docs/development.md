# Development

## Prerequisites

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- SQL Server. The default connection string points to `localhost\SQLEXPRESS` with Windows authentication.
- [Node.js](https://nodejs.org) 20.19 or newer, for the frontend
- Optional: `dotnet tool install --global dotnet-ef`, to create migrations

## Configuration

The settings that are not secret are in `Authdoc/appsettings.json`:

| Setting | Default | Meaning |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | `localhost\SQLEXPRESS`, database `Authdoc` | The SQL Server database |
| `Jwt:Issuer` / `Jwt:Audience` | `Authdoc` / `Users` | Checked in every token |
| `Jwt:ExpirationInMinutes` | `15` | Lifetime of the access token |
| `Jwt:RefreshTokenExpirationInDays` | `7` | Lifetime of the refresh token |
| `Jwt:RefreshTokenReuseGraceSeconds` | `10` | A used refresh token that comes back within this time only gets `401`, without the reuse alarm |
| `RateLimiting:LoginPermitLimit` | `5` | Sign-in and password change, per minute per IP |
| `RateLimiting:RegisterPermitLimit` | `5` | Sign-up, per minute per IP |
| `RateLimiting:RefreshPermitLimit` | `30` | Refresh and logout, per minute per IP |
| `FORWARDEDHEADERS_ENABLED` | `true` (`false` in `appsettings.Development.json`) | Reads the client IP from the `X-Forwarded-For` header of the Azure proxy (see below) |
| `Authentication:Microsoft:ClientId` | empty (feature off) | The Application (client) id of the app registration in Microsoft Entra. Public, not a secret |
| `Authentication:Microsoft:RedirectUri` | `http://localhost:5173/api/auth/microsoft/callback` in `appsettings.Development.json` | Where Microsoft sends the person back. Must be one of the redirect URIs of the app registration |
| `Authentication:Microsoft:Authority` | `https://login.microsoftonline.com/common/v2.0` | `common`: personal and work or school accounts |

### Client IP behind the Azure proxy

On Azure App Service, every request passes through Azure's front-end proxy, which adds the real client IP to the `X-Forwarded-For` header. Without help, the API would see the proxy, and the rate limit would count every client together.

`FORWARDEDHEADERS_ENABLED` is a built-in ASP.NET Core switch (the environment variable `ASPNETCORE_FORWARDEDHEADERS_ENABLED`). When it is `true`, the framework adds the Forwarded Headers middleware first in the pipeline. It trusts the proxy in front of the API and reads only the last value of `X-Forwarded-For`, which is the one the proxy adds, so a fake value sent by a client is ignored.

It is `false` in development: there is no proxy on your machine, so a client could send a new fake IP on every request and never reach the rate limit. Keep it `false` anywhere the API can be called without a proxy in front of it.

The secrets are never in the repository. In development they come from [User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets); in any other environment, from environment variables:

| Setting | Environment variable | Required |
|---|---|---|
| JWT signing key | `Jwt__Key` | Always |
| Initial admin password | `SeedData__AdminPassword` | While no admin exists |
| Connection string | `ConnectionStrings__DefaultConnection` | Outside your machine |
| File storage connection string | `ConnectionStrings__FileStorage` | Outside your machine (development uses Azurite) |
| Microsoft client secret | `Authentication__Microsoft__ClientSecret` | Only for Sign in with Microsoft |

### JWT signing key

`Jwt:Key` must have at least 32 bytes (HS256); with less, the API does not start. Generate a random key once:

```powershell
cd Authdoc
$bytes = New-Object byte[] 64
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
dotnet user-secrets set "Jwt:Key" ([Convert]::ToBase64String($bytes))
```

```bash
cd Authdoc
dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 64 | tr -d '\n')"
```

### Initial admin password

```bash
cd Authdoc
dotnet user-secrets set "SeedData:AdminPassword" "<your-strong-password>"
```

### File storage

Document files go to Azure Blob Storage, behind `IFileStorage` (`Authdoc/Src/Storage`). The API does not start without `ConnectionStrings:FileStorage`. The container name is `FileStorage:ContainerName` (default `documents`); the API creates it, private, the first time it saves a file.

**On your machine**, `appsettings.Development.json` already points to [Azurite](https://learn.microsoft.com/azure/storage/common/storage-use-azurite), the free storage emulator (`UseDevelopmentStorage=true`, not a secret). The API starts without it; only the file routes fail until it runs. Start it in another terminal (it needs Node.js, which the frontend needs too):

```bash
npx azurite --silent --location .azurite
```

The files stay in the `.azurite` folder; delete it to start empty. The tests use an in-memory storage and need neither Azurite nor Azure.

**In Azure**, create the storage account once, in the same region as the API, with no public access, and give its connection string to the App Service:

```powershell
# Only once per subscription: a new subscription cannot create storage accounts before this
# (the next commands fail with "SubscriptionNotFound"). It is free.
az provider register --namespace Microsoft.Storage --wait

az storage account create --name <storage-account> --resource-group <resource-group> --location francecentral --sku Standard_LRS --kind StorageV2 --min-tls-version TLS1_2 --allow-blob-public-access false
$conn = az storage account show-connection-string --name <storage-account> --resource-group <resource-group> --query connectionString -o tsv
az storage container create --name documents --public-access off --connection-string $conn
# -o none: without it, the command prints every app setting of the site, secrets included.
az webapp config appsettings set --name <app-name> --resource-group <resource-group> --settings "ConnectionStrings__FileStorage=$conn" -o none
```

Do this before the deploy of a version with file storage, or the API stops at start-up (HTTP 500.30).

### Sign in with Microsoft

The feature is **off** until the client id, the client secret and the redirect URI are all set. Without them the API starts normally, password sign-in works, and `GET /api/auth/microsoft/start` redirects to `/sign-in/microsoft#error=unavailable`. The tests use a fake Microsoft and need no setup.

To turn it on, create one app registration in Microsoft Entra, once. It is free, with no charge per sign-in, and one registration serves both production and your machine:

1. **Azure portal → Microsoft Entra ID → App registrations → New registration.**
   - Name: `Authdoc`.
   - Supported account types: **Accounts in any organizational directory and personal Microsoft accounts**.
   - Redirect URI: platform **Web**, `https://<app-host>/api/auth/microsoft/callback` (the production address).
   - After it is created, open **Authentication** and add a second Web redirect URI: `http://localhost:5173/api/auth/microsoft/callback`.
2. **Overview:** copy the **Application (client) ID**.
3. **Certificates & secrets → New client secret.** Write down its expiry date (at most 2 years). Copy the **Value** (not the Secret ID); it is shown only once. Never paste it in a chat, an issue or a commit.
4. **Token configuration → Add optional claim → ID:** select `email` and `xms_edov`. Accept the Microsoft Graph `email` permission when the portal asks. Without `xms_edov`, work or school accounts get `#error=email_not_verified`.

**On your machine**, in User Secrets (type the secret in your own terminal):

```bash
cd Authdoc
dotnet user-secrets set "Authentication:Microsoft:ClientId" "<client-id>"
dotnet user-secrets set "Authentication:Microsoft:ClientSecret" "<client-secret-value>"
```

`appsettings.Development.json` already has the redirect URI for the Vite address (`http://localhost:5173`). The flow must go through the web app, because the callback goes back to its `/sign-in/microsoft` page: start the API and `npm run dev`, then open `http://localhost:5173`. If Vite runs on another port, set `Authentication:Microsoft:RedirectUri` in User Secrets and add the same URI to the app registration.

**In Azure**, give the three settings to the App Service:

```powershell
$secret = Read-Host "Client secret value" -MaskInput
# -o none: without it, the command prints every app setting of the site, secrets included.
az webapp config appsettings set --name <app-name> --resource-group <resource-group> -o none --settings `
  "Authentication__Microsoft__ClientId=<client-id>" `
  "Authentication__Microsoft__ClientSecret=$secret" `
  "Authentication__Microsoft__RedirectUri=https://<app-host>/api/auth/microsoft/callback"
```

If Microsoft answers "The client does not exist or is not enabled for consumers", check two things: the `ClientId` setting is the Application (client) ID (a GUID), not the secret, and the supported account types include personal Microsoft accounts (`az ad app show --id <client-id> --query signInAudience` must print `AzureADandPersonalMicrosoftAccount`).

When the secret expires, Sign in with Microsoft stops (`#error=failed`, and the log says Microsoft refused the code) until a new secret is set in the same places. Password sign-in keeps working.

## The first admin

Anyone can create an account, but a new account is always a `User`, and only an admin can give the `Admin` role. So the first admin is created when the API starts (`Authdoc/Src/Data/DbInitializer.cs`):

1. It applies the pending migrations. The database is created if it does not exist.
2. If an admin already exists, it does nothing, so it is safe on every start.
3. If a normal user already has the admin email, the API stops with a clear message. It never promotes that user, because that person does not know the seed password. This can only happen when no admin exists anymore, for example after a database restore. To fix it, delete or rename that user and start again.
4. Otherwise it creates the admin `admin@system.com` with the password from `SeedData:AdminPassword`.

Change the admin password on the first sign-in in any shared environment.

## Running

```bash
dotnet run --project Authdoc      # API on http://localhost:5297
cd frontend && npm install && npm run dev   # app on http://localhost:5173
```

The frontend forwards every `/api` request to the API, so start the API first. See [Frontend](frontend.md) for the other npm commands.

## Database

The schema changes only through EF Core migrations, and the API applies them at startup.

```bash
dotnet ef migrations add <PascalCaseName> --project Authdoc --output-dir Src/Data/Migrations
```

Read the generated migration before the commit, and never edit a migration that was already applied.

### Retry on temporary errors

The production database is on the Azure SQL free offer, which pauses after 60 minutes without use. The first request after a pause waits while it wakes up, which can take about a minute. To handle that, `Program.cs` turns on `EnableRetryOnFailure`: when SQL Server returns a temporary error, EF Core waits and tries again, up to 6 times with a delay of at most 30 seconds. A request can therefore wait about a minute before it fails for good.

With the retry on, EF Core refuses a transaction opened with `BeginTransactionAsync` unless the work runs inside `Database.CreateExecutionStrategy().ExecuteAsync(...)`. `UserService` does this for changing a role and deleting a user. Any new code that opens its own transaction must do the same, or it returns 500 on SQL Server. The in-memory test database has no retry, so the tests do not catch this.

## Tests

```bash
dotnet test
```

| Type | What it covers |
|---|---|
| Unit | Email validation, the admin seed, and the rules of `AuthService` (too long passwords, logout, a refresh token used twice at the same time, reuse detection), `UserService` (last admin, role change, deletion) and `DocumentService` (each operation reaches only the owner's documents) |
| Integration | The whole API over HTTP with `WebApplicationFactory`: sign-up, sign-in, refresh, logout, password change, users, documents (including `404` for another user's document), pagination, rate limiting and error codes |

The tests use an in-memory database and their own settings, so they need neither SQL Server nor User Secrets. The frontend has its own unit tests (Vitest): run `npm test` in `frontend/` (see [Frontend](frontend.md#running)).

## CI/CD

The pipeline (`azure-pipelines.yml`) runs on every change to `main`:

1. Installs, lints, tests and builds the frontend with Node.js 24, then copies `frontend/dist` to `Authdoc/wwwroot`
2. Restores and builds the API in `Release`
3. Runs the API tests; a failed test stops the pipeline
4. Publishes the API, with the frontend in `wwwroot`, as the `drop` artifact
5. Deploys to Azure App Service, only when `deployEnabled` is `'true'`

The deploy is on, so every merge to `main` goes to production. A frontend lint or build error, or a failed test of the frontend or the API, stops the pipeline before the deploy.

### Frontend in production

In production the API serves the frontend, so both share one address and the API needs no CORS:

- `/api/...` goes to the endpoints. An unknown `/api` route returns `404`.
- A file in `wwwroot`, like `/assets/index-abc123.js`, is served as it is. Files under `/assets` have a hash in their name, so the browser may cache them for a year.
- Any other route, like `/documents`, returns `index.html` without cache, and React Router shows the page.

`Authdoc/wwwroot/` is build output and is not in Git. To try the production setup locally, run `npm run build` in `frontend/`, copy `frontend/dist` to `Authdoc/wwwroot`, and start the API. Delete the folder afterwards, or the API keeps serving that old build.
