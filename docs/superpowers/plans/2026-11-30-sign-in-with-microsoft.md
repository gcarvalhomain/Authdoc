# Sign in with Microsoft Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let a person sign in to Authdoc with a Microsoft account (personal or work/school), with the OpenID Connect flow run entirely by the API, and link it to an existing password account only after the password is proven once.

**Architecture:** The API redirects to Microsoft (authorization code + PKCE + client secret), receives the callback, redeems the code server to server, validates the ID token against Microsoft's published keys, and hands the browser a one-time result code in the URL fragment. The React page trades that code for a normal Authdoc session (`LoginResponse`), or asks for the password when the email already belongs to an unlinked account.

**Tech Stack:** ASP.NET Core 10 Minimal API, EF Core 10 + SQL Server, `Microsoft.IdentityModel.Protocols.OpenIdConnect` and `Microsoft.IdentityModel.JsonWebTokens` (already present through the JWT bearer package), xUnit; React 19 + TypeScript, React Router 7, plain CSS.

**Spec:** `docs/superpowers/specs/2026-11-30-sign-in-with-microsoft-design.md`

## Global Constraints

- No new NuGet or npm package.
- The API must start without `Authentication:Microsoft:*` settings; the feature is then off (`#error=unavailable`).
- Microsoft tokens and authorization codes never reach the browser and never go to a log. Only the SHA-256 hash of `state` and of the one-time result code is stored (reuse the hashing of `AuthService.HashToken`, hex of SHA-256).
- Identity key: `{tid}:{oid}`. Personal-account tenant id: `9188040d-6c67-4c5b-b112-36a304b66dad`. A work/school email is verified only with the claim `xms_edov` = true.
- Lifetimes: sign-in attempt 10 minutes; one-time result 10 minutes; 5 wrong passwords end a pending link.
- Redirect targets: only `/sign-in/microsoft#result=<code>` or `/sign-in/microsoft#error=<cancelled|unavailable|email_not_verified|failed>`. No "return to" parameter.
- Error codes (exact): `ACCOUNT_LINK_REQUIRED` (409, body adds `email`), `MICROSOFT_RESULT_INVALID` (400), `MICROSOFT_ALREADY_LINKED` (409), `PASSWORD_ALREADY_SET` (400), `PASSWORD_NOT_SET` (400); existing `INVALID_CREDENTIALS` (401).
- Rate limit policy `login` on start, exchange and link.
- Follow `CLAUDE.md`: Endpoint → Service → DbContext, result enums for expected failures, `sealed record` responses with `From`, tests named `Method_Condition_ExpectedResult` with Arrange/Act/Assert, one commit per concern, `type: short text`, no AI attribution.
- Every merge to `main` deploys: PR 1 (Tasks 1–6) must leave production working with the feature off; PR 2 (Tasks 7–9) merges only after the admin's Azure setup.
- Expired rows are removed with `RemoveRange` on queried rows, not `ExecuteDeleteAsync` (the InMemory test provider does not support it).

## Review Focus

1. **The callback URL is opened twice** (reload, back button): the attempt is already used, so the second visit redirects to `#error=failed` and creates nothing. → Task 4 test `CompleteAsync_StateUsedTwice_SecondRedirectsToFailed`.
2. **The user cancels at Microsoft** (`error=access_denied` on the callback): `#error=cancelled`, not `failed`. → Task 4 test `CompleteAsync_AccessDenied_RedirectsToCancelled`.
3. **The Microsoft email differs only in case** from an existing account (`Maria@Outlook.com` vs `maria@outlook.com`): it is case 3 (link required), not a second account or a 500. → Task 4 test `CompleteAsync_EmailDiffersInCase_RequiresLink`.
4. **A Microsoft-only account (no password) at the password sign-in form**: `401 INVALID_CREDENTIALS`, never a 500 from a null hash. → Task 1 test `LoginAsync_UserWithoutPassword_ReturnsNull`.
5. **The same new Microsoft identity completes twice at once** (two tabs): the unique indexes stop the second user; the second callback ends in `#error=failed`, not a 500. → Task 4: catch `IsUniqueViolation()` in `CompleteAsync`; test `CompleteAsync_UniqueViolationOnCreate_RedirectsToFailed` with a context that throws on save is optional; at least the catch is reviewed.

---

## PR 1: Backend

### Task 1: Accounts without a password

**Files:**
- Modify: `Authdoc/Src/Models/Entities/User.cs` (`PasswordHash` → `string?`)
- Modify: `Authdoc/Src/Application/Services/AuthService.cs` (`LoginAsync`, `ChangePasswordAsync`, new `SetPasswordAsync`)
- Modify: `Authdoc/Src/Application/DTOs/UserResponse.cs` (`HasPassword`)
- Create: `Authdoc/Src/Application/DTOs/SetPasswordRequest.cs`
- Modify: `Authdoc/Src/Endpoints/EndpointsAuth.cs` (`POST /api/auth/password/set`, `PUT /api/auth/password` maps `PasswordNotSet`)
- Modify: `Authdoc/Src/Responses/ApiErrors.cs` (`PasswordAlreadySet`, `PasswordNotSet`)
- Test: `Authdoc.Tests/AuthServiceTests.cs`, `Authdoc.Tests/Integration/ChangePasswordTests.cs`

**Interfaces:**
- Produces: `User.PasswordHash : string?` (null = no password); `UserResponse.HasPassword : bool`; `AuthService.SetPasswordAsync(Guid userId, SetPasswordRequest request) : Task<SetPasswordResult>` with `enum SetPasswordResult { Success, UserNotFound, PasswordAlreadySet }`; `ChangePasswordResult.PasswordNotSet` (new value).
- `SetPasswordRequest { required string NewPassword; required string ConfirmationPassword }` (class, like the other requests).

- [ ] **Step 1: Write the failing tests**
  - `LoginAsync_UserWithoutPassword_ReturnsNull`: a user with `PasswordHash = null`; `LoginAsync` with any password returns `null` (no exception).
  - `ChangePasswordAsync_UserWithoutPassword_ReturnsPasswordNotSet`.
  - `SetPasswordAsync_UserWithoutPassword_SavesHashAndReturnsSuccess`: afterwards `LoginAsync` with the new password returns a session.
  - `SetPasswordAsync_UserWithPassword_ReturnsPasswordAlreadySet`.
  - Integration `SetPassword_UserWithPassword_Returns400PasswordAlreadySet` (`POST /api/auth/password/set`, code `PASSWORD_ALREADY_SET`) and `Me_PasswordUser_HasPasswordTrue` (`GET /api/auth/me` → `hasPassword: true`).
- [ ] **Step 2: Run** `dotnet test --filter "FullyQualifiedName~AuthServiceTests|FullyQualifiedName~ChangePasswordTests"` → the new tests FAIL (compile errors count).
- [ ] **Step 3: Implement.** `LoginAsync`: when `user.PasswordHash is null`, hash anyway (same timing as an unknown email) and return `null`. `SetPasswordAsync`: hash the new password, save; do not change the security stamp (no session to end). The endpoint validates the password with the same rules and codes as sign-up (`PASSWORD_REQUIRED`, `PASSWORD_TOO_SHORT`, `PASSWORD_TOO_LONG`, `PASSWORDS_DO_NOT_MATCH`), signed-in user from `ClaimTypes.NameIdentifier`, `204` on success. `PUT /api/auth/password` maps `PasswordNotSet` → `400 PASSWORD_NOT_SET`.
- [ ] **Step 4: Migration.** `dotnet ef migrations add AllowUsersWithoutPassword --project Authdoc --output-dir Src/Data/Migrations`. Read it: only `AlterColumn` of `PasswordHash` to nullable, no data loss.
- [ ] **Step 5: Run** `dotnet test` → all PASS.
- [ ] **Step 6: Commit** `feat: allow accounts without a password and add set password`

### Task 2: External logins and the sign-in table

**Files:**
- Create: `Authdoc/Src/Models/Entities/ExternalLogin.cs`, `Authdoc/Src/Models/Entities/MicrosoftSignIn.cs`
- Modify: `Authdoc/Src/Models/Entities/User.cs` (navigation `ICollection<ExternalLogin> ExternalLogins`)
- Modify: `Authdoc/Src/Data/ManagerDbContext.cs`
- Modify: `Authdoc/Src/Application/DTOs/UserResponse.cs` (`MicrosoftConnected`)
- Modify: the services that load a `User` for a `UserResponse` (`UserService`, `AuthService`): `.Include(u => u.ExternalLogins)`
- Test: `Authdoc.Tests/UserServiceTests.cs`

**Interfaces:**
- Produces: `ExternalLogin { Guid Id; Guid UserId; User User; string Provider; string ProviderKey; DateTime CreatedAt; const string MicrosoftProvider = "Microsoft"; const int ProviderMaxLength = 20; const int ProviderKeyMaxLength = 100 }`. Unique index (`Provider`, `ProviderKey`); cascade delete from `User`.
- Produces: `MicrosoftSignIn { Guid Id; string StateHash; string Nonce; string CodeVerifier; DateTime CreatedAt; DateTime ExpiresAt; DateTime? UsedAt; string? ResultCodeHash; DateTime? ResultExpiresAt; MicrosoftSignInOutcome? Outcome; Guid? UserId; string? PendingProviderKey; string? PendingEmail; int FailedLinkAttempts }` with `enum MicrosoftSignInOutcome { SignIn = 1, LinkRequired = 2 }`. Unique index on `StateHash`, unique filtered index on `ResultCodeHash` (not null). `DbSet`s `ExternalLogins`, `MicrosoftSignIns`.
- Produces: `UserResponse.MicrosoftConnected : bool` = `user.ExternalLogins.Any(l => l.Provider == ExternalLogin.MicrosoftProvider)`.

- [ ] **Step 1: Write the failing test** `GetByIdAsync_UserWithMicrosoftLogin_ReturnsMicrosoftConnectedTrue` (and `False` without one).
- [ ] **Step 2: Run** `dotnet test --filter UserServiceTests` → FAIL.
- [ ] **Step 3: Implement** the entities, the `DbContext` configuration (lengths from the constants), the navigation and the `Include`s.
- [ ] **Step 4: Migration** `AddMicrosoftSignIn`. Read it: two `CreateTable`s and their indexes, nothing else.
- [ ] **Step 5: Run** `dotnet test` → all PASS.
- [ ] **Step 6: Commit** `feat: add external logins and the Microsoft sign-in table`

### Task 3: Microsoft settings, the client and the ID token validator

**Files:**
- Create: `Authdoc/Src/Identity/MicrosoftSignInOptions.cs`, `MicrosoftIdentity.cs`, `IMicrosoftIdentityClient.cs`, `MicrosoftIdentityClient.cs`, `MicrosoftIdTokenValidator.cs`
- Modify: `Authdoc/Program.cs` (options binding from `Authentication:Microsoft`, `AddHttpClient<IMicrosoftIdentityClient, MicrosoftIdentityClient>()`, singleton `IConfigurationManager<OpenIdConnectConfiguration>` for `{Authority}/.well-known/openid-configuration`, singleton validator)
- Modify: `Authdoc/appsettings.json` (`Authentication:Microsoft:ClientId` empty, `Authority` = `https://login.microsoftonline.com/common/v2.0`), `Authdoc/appsettings.Development.json` (`RedirectUri` = `http://localhost:5199/api/auth/microsoft/callback`)
- Test: `Authdoc.Tests/MicrosoftIdTokenValidatorTests.cs`

**Interfaces:**
- Produces: `MicrosoftSignInOptions { string? ClientId; string? ClientSecret; string? RedirectUri; string Authority; bool IsConfigured }` (`IsConfigured` = all three set).
- Produces: `sealed record MicrosoftIdentity(string TenantId, string ObjectId, string? Email, bool EmailVerified, string? Name) { string ProviderKey => $"{TenantId}:{ObjectId}"; }`.
- Produces: `MicrosoftIdTokenValidator(IConfigurationManager<OpenIdConnectConfiguration> metadata, IOptions<MicrosoftSignInOptions> options)` with `Task<MicrosoftIdentity?> ValidateAsync(string idToken, string expectedNonce)`. Returns `null` on any failure (logs the reason, never the token).
- Produces: `IMicrosoftIdentityClient { Uri BuildAuthorizeUrl(string state, string nonce, string codeChallenge); Task<MicrosoftIdentity?> RedeemCodeAsync(string code, string codeVerifier, string expectedNonce); }`. The real one posts to `{tenantless token endpoint}` (`https://login.microsoftonline.com/common/oauth2/v2.0/token`) with `grant_type=authorization_code`, `client_id`, `client_secret`, `code`, `redirect_uri`, `code_verifier`, then calls the validator. Authorize URL: `https://login.microsoftonline.com/common/oauth2/v2.0/authorize` with `response_type=code`, `response_mode=query`, `scope=openid profile email`, `code_challenge_method=S256`, `prompt=select_account`.

- [ ] **Step 1: Write the failing tests** (an RSA key, a `JsonWebTokenHandler`-made token, a `StaticConfigurationManager<OpenIdConnectConfiguration>` holding the key):
  - `ValidateAsync_PersonalAccount_ReturnsVerifiedEmail` (`tid` = personal tenant, no `xms_edov` → `EmailVerified == true`).
  - `ValidateAsync_WorkAccountWithXmsEdovTrue_ReturnsVerifiedEmail`; `ValidateAsync_WorkAccountWithoutXmsEdov_ReturnsUnverifiedEmail` (`EmailVerified == false`).
  - `ValidateAsync_WrongAudience_ReturnsNull`; `ValidateAsync_IssuerOfAnotherTenant_ReturnsNull` (issuer tenant ≠ `tid`); `ValidateAsync_Expired_ReturnsNull`; `ValidateAsync_WrongNonce_ReturnsNull`; `ValidateAsync_SignedWithUnknownKey_ReturnsNull`.
- [ ] **Step 2: Run** `dotnet test --filter MicrosoftIdTokenValidatorTests` → FAIL.
- [ ] **Step 3: Implement.** Issuer check: read `tid`, require `iss == $"https://login.microsoftonline.com/{tid}/v2.0"`. `xms_edov` may arrive as bool or as `"1"`/`"true"`; accept those. Email from `email`, then `preferred_username` only when it contains `@` and the account is personal.
- [ ] **Step 4: Run** `dotnet test` → all PASS. Run the API with no Microsoft settings (`dotnet run --project Authdoc`): it starts.
- [ ] **Step 5: Commit** `feat: validate Microsoft ID tokens`

### Task 4: The sign-in service

**Files:**
- Create: `Authdoc/Src/Application/Services/MicrosoftSignInService.cs`
- Modify: `Authdoc/Src/Application/Services/AuthService.cs` (`CreateSessionAsync` becomes `public`; `HashToken` moves to a shared `internal static` helper, for example `Authdoc/Src/Validators/TokenHash.cs`, used by both)
- Modify: `Authdoc/Program.cs` (`AddScoped<MicrosoftSignInService>()`)
- Create: `Authdoc.Tests/FakeMicrosoftIdentityClient.cs`
- Test: `Authdoc.Tests/MicrosoftSignInServiceTests.cs`

**Interfaces:**
- Consumes: Task 2 entities, Task 3 `IMicrosoftIdentityClient`, `MicrosoftIdentity`, `MicrosoftSignInOptions`; `AuthService.CreateSessionAsync(User) : Task<LoginResponse>`; `EmailValidator.Normalize`.
- Produces:
  - `Task<Uri?> StartAsync()` — `null` when not configured. Saves an attempt (random 32-byte `state` and `nonce`, PKCE verifier of 32 random bytes base64url, challenge = base64url SHA-256), deletes expired rows.
  - `Task<string> CompleteAsync(string? code, string? state, string? error)` — returns the redirect target: `/sign-in/microsoft#result=<code>` or `#error=<reason>`. `error == "access_denied"` → `cancelled`; unknown/used/expired state, failed redeem, or a unique violation → `failed`; no email or unverified → `email_not_verified`. Marks the attempt used before redeeming.
  - `Task<MicrosoftExchangeResult> ExchangeAsync(string resultCode)` with `sealed record MicrosoftExchangeResult(MicrosoftExchangeStatus Status, LoginResponse? Session, string? Email)` and `enum MicrosoftExchangeStatus { SignedIn, LinkRequired, Invalid }`.
  - `Task<MicrosoftLinkResult> LinkAsync(string resultCode, string password)` with `sealed record MicrosoftLinkResult(MicrosoftLinkStatus Status, LoginResponse? Session)` and `enum MicrosoftLinkStatus { SignedIn, InvalidCredentials, Invalid, AlreadyLinked }`.
- `FakeMicrosoftIdentityClient`: `public MicrosoftIdentity? NextIdentity { get; set; }`; `BuildAuthorizeUrl` returns `https://login.example/authorize?state=...`; `RedeemCodeAsync` returns `NextIdentity`.

- [ ] **Step 1: Write the failing tests** (InMemory context, the fake client):
  - `StartAsync_NotConfigured_ReturnsNull`.
  - `CompleteAsync_NewIdentityNewEmail_CreatesUserWithoutPasswordAndRedirectsWithResult` → then `ExchangeAsync` → `SignedIn`, user has `PasswordHash == null`, one `ExternalLogin` with key `{tid}:{oid}`.
  - `CompleteAsync_LinkedIdentity_SignsInSameUser` (no second user, even if the email at Microsoft changed).
  - `CompleteAsync_EmailOfPasswordAccount_RequiresLink` → `ExchangeAsync` → `LinkRequired` with that email; nothing linked yet.
  - `CompleteAsync_EmailDiffersInCase_RequiresLink` (Review Focus 3).
  - `CompleteAsync_UnverifiedEmail_RedirectsToEmailNotVerified`; `CompleteAsync_AccessDenied_RedirectsToCancelled`; `CompleteAsync_UnknownState_RedirectsToFailed`; `CompleteAsync_StateUsedTwice_SecondRedirectsToFailed`; `CompleteAsync_ExpiredAttempt_RedirectsToFailed`.
  - `ExchangeAsync_UsedTwice_SecondIsInvalid`; `ExchangeAsync_Expired_IsInvalid`; `ExchangeAsync_LinkRequired_DoesNotUseTheResult` (a second exchange still answers `LinkRequired`).
  - `LinkAsync_RightPassword_LinksAndSignsIn`; `LinkAsync_WrongPassword_ReturnsInvalidCredentials`; `LinkAsync_FiveWrongPasswords_ThenInvalid`; `LinkAsync_AccountAlreadyHasMicrosoft_ReturnsAlreadyLinked`; `LinkAsync_AccountWithoutPassword_ReturnsInvalidCredentials`.
- [ ] **Step 2: Run** `dotnet test --filter MicrosoftSignInServiceTests` → FAIL.
- [ ] **Step 3: Implement.** Name: `name` claim trimmed and cut to `User.NameMaxLength`, else the part before `@`. Role `User`. A new user and its `ExternalLogin` are saved in one `SaveChangesAsync`. Wrap `CompleteAsync`'s save in `catch (DbUpdateException e) when (e.IsUniqueViolation())` → `failed` (Review Focus 5). The one-time result code: 32 random bytes, base64url; store its hash only.
- [ ] **Step 4: Run** `dotnet test` → all PASS.
- [ ] **Step 5: Commit** `feat: add the Microsoft sign-in service`

### Task 5: The routes

**Files:**
- Create: `Authdoc/Src/Endpoints/EndpointsMicrosoftSignIn.cs` (`MapMicrosoftSignInEndpoints`), `Authdoc/Src/Application/DTOs/MicrosoftExchangeRequest.cs`, `MicrosoftLinkRequest.cs`
- Modify: `Authdoc/Program.cs` (map the endpoints), `Authdoc/Src/Responses/ApiErrors.cs` (`AccountLinkRequired`, `MicrosoftResultInvalid`, `MicrosoftAlreadyLinked`)
- Modify: `Authdoc.Tests/Integration/AuthdocApiFactory.cs` (replace `IMicrosoftIdentityClient` with a `FakeMicrosoftIdentityClient` property, set `Authentication:Microsoft:ClientId`, `ClientSecret`, `RedirectUri` test values)
- Test: `Authdoc.Tests/Integration/MicrosoftSignInEndpointsTests.cs`

**Interfaces:**
- Consumes: Task 4 service.
- Produces: `GET /api/auth/microsoft/start` → `302` to Microsoft, or `302` to `/sign-in/microsoft#error=unavailable`; `GET /api/auth/microsoft/callback?code&state&error` → `302` to the service's target; `POST /api/auth/microsoft/exchange { result }` → `200 LoginResponse` | `409 { code: "ACCOUNT_LINK_REQUIRED", message, email }` | `400 MICROSOFT_RESULT_INVALID`; `POST /api/auth/microsoft/link { result, password }` → `200 LoginResponse` | `401 INVALID_CREDENTIALS` | `400 MICROSOFT_RESULT_INVALID` | `409 MICROSOFT_ALREADY_LINKED`. `login` rate limit on start, exchange and link. Empty `result` or `password` → `400 INVALID_REQUEST`.

- [ ] **Step 1: Write the failing tests** (client with `AllowAutoRedirect = false`):
  - `Start_Configured_RedirectsToMicrosoftWithState` (Location host `login.example`, has `state`).
  - `FullFlow_NewIdentity_ReturnsSession`: start → read `state` → callback with `code=x&state=...` → Location `/sign-in/microsoft#result=...` → exchange → `200`, token works on `GET /api/auth/me` (`hasPassword: false`, `microsoftConnected: true`).
  - `FullFlow_EmailOfPasswordAccount_Returns409ThenLinks` (exchange `409` with `email`; link with the password `200`).
  - `Callback_AccessDenied_RedirectsToCancelled`; `Exchange_UnknownResult_Returns400MicrosoftResultInvalid`; `Link_WrongPassword_Returns401InvalidCredentials`.
  - In `StartupConfigurationTests`: `Start_NotConfigured_RedirectsToUnavailable` (a factory with empty Microsoft settings starts and answers the redirect).
- [ ] **Step 2: Run** `dotnet test --filter "MicrosoftSignInEndpointsTests|StartupConfigurationTests"` → FAIL.
- [ ] **Step 3: Implement** the endpoints (HTTP only; rules stay in the service). Redirects use `Results.Redirect(target)` with the relative target.
- [ ] **Step 4: Run** `dotnet test` and `dotnet format --verify-no-changes` → PASS.
- [ ] **Step 5: Commit** `feat: add the Sign in with Microsoft routes`

### Task 6: Backend docs and PR 1

**Files:**
- Modify: `docs/api.md` (the five routes, `hasPassword`/`microsoftConnected`, the new error codes in the table, the flow), `docs/security.md` (the flow, `tid`+`oid`, `xms_edov`, the password to link, the secret; remove "The email is not verified" only for Microsoft accounts: password sign-up still is), `docs/development.md` (settings table, the Entra setup steps, User Secrets for the client secret, the feature off without settings).

- [ ] **Step 1: Write the docs** (English, like the rest).
- [ ] **Step 2: Verify** `dotnet test`, `dotnet format --verify-no-changes`, the API starting without Microsoft settings, and `git merge-tree --write-tree --quiet HEAD <branch>` against every open branch → no conflict.
- [ ] **Step 3: Commit** `docs: describe Sign in with Microsoft`
- [ ] **Step 4: With the admin's OK,** push and open PR 1 (`az repos pr create`, description one line per argument, no double quotes or `<>`; read it back). The PR lists the Entra setup steps for the admin.

---

## PR 2: Frontend (after PR 1 is merged and the admin did the Entra setup)

### Task 7: Calls, types and the button

**Files:**
- Modify: `frontend/src/api/types.ts` (`UserResponse.hasPassword`, `microsoftConnected`), `frontend/src/features/auth/api.ts` (`exchangeMicrosoftResult(result: string): Promise<LoginResponse>`, `linkMicrosoft(result: string, password: string): Promise<LoginResponse>`, `setPassword(request: { newPassword: string; confirmationPassword: string }): Promise<void>`), `frontend/src/shared/errors/errorMessages.ts` (texts for the new codes)
- Create: `frontend/src/features/auth/MicrosoftSignInButton.tsx` + `.css` (a link `href="/api/auth/microsoft/start"` styled as a button, Microsoft's four-square logo as inline SVG, text "Sign in with Microsoft"; an "or" divider above it)
- Modify: `LoginPage.tsx`, `RegisterPage.tsx` (the button under the form)

- [ ] **Step 1: Implement**; `npm run build` and `npm run lint` → no errors.
- [ ] **Step 2: Browser check** (Vite 5199, the API from `main` on 5297 with no Microsoft settings): the button appears on both pages and leads to `/sign-in/microsoft#error=unavailable` (that page comes in Task 8; until then the Not found page is expected).
- [ ] **Step 3: Commit** `feat: add the Sign in with Microsoft button`

### Task 8: The callback page

**Files:**
- Create: `frontend/src/features/auth/MicrosoftCallbackPage.tsx`
- Modify: `frontend/src/app/App.tsx` (public route `/sign-in/microsoft`)

**Interfaces:** Consumes Task 7 calls and `useAuth().signIn(LoginResponse)`.

- [ ] **Step 1: Implement.** On mount: read `location.hash` (`result` or `error`), then `history.replaceState` to `/sign-in/microsoft` without the fragment. `result` → `exchangeMicrosoftResult`: `200` → `signIn` and `navigate('/documents', { replace: true })`; `409 ACCOUNT_LINK_REQUIRED` → a `Card` with "An Authdoc account already uses {email}. Enter its password once to connect Microsoft.", a password `Input` and **Connect** → `linkMicrosoft` → sign in; other errors → `Alert` + link to `/login`. `error` → the message for `cancelled`, `unavailable`, `email_not_verified`, `failed` + link to `/login`. Guard the effect so React's double effect in development does not exchange twice (a `useRef` flag), because a result works once.
- [ ] **Step 2: Browser check** with a real app registration (the admin's User Secrets): new Microsoft account → `/documents`; the link case; cancel at Microsoft → "cancelled" message; reload of the callback page → no second exchange. Without settings: the "unavailable" message.
- [ ] **Step 3: Commit** `feat: finish the Microsoft sign-in on the callback page`

### Task 9: Account page, set password, docs and PR 2

**Files:**
- Modify: `frontend/src/features/auth/AccountPage.tsx` ("Microsoft: connected" row when `microsoftConnected`; link "Set a password" to `/account/password/set` when `!hasPassword`, else "Change password" as today)
- Create: `frontend/src/features/auth/SetPasswordPage.tsx` (new password + confirmation, `204` → back to `/account` with "Your password was set.")
- Modify: `frontend/src/app/App.tsx` (signed-in route `/account/password/set`), `docs/frontend.md`, `README.md` (feature, security highlight, roadmap: Sign in with Microsoft done)

- [ ] **Step 1: Implement**; `npm run build`, `npm run lint` → no errors.
- [ ] **Step 2: Browser check:** a Microsoft-only account sees "Set a password", sets one, then signs in with email and password too; a password account sees "Change password".
- [ ] **Step 3: Commit** `feat: show the Microsoft connection and let accounts set a password` and `docs: describe Sign in with Microsoft in the web app`
- [ ] **Step 4: Verify** merge-tree against open branches; with the admin's OK, push and open PR 2.
