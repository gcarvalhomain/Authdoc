# Security

The main promise of Authdoc:

> **Each user accesses only their own documents.**

The `Admin` role manages accounts, but it gives no access to other users' documents.

## How the API protects users and documents

### Authentication

- **JWT, signed with HMAC-SHA256.** The token carries the user id, name, email, role and security stamp. The API checks the issuer, audience, lifetime and signature on every request.
- **A database check on every request.** After the signature, the API checks that the user still exists, still has the role in the token and still has the same security stamp. So a deleted user, a changed role or a changed password blocks the old token at once (`401 UNAUTHORIZED`).
- **Security stamp.** A password change creates a new stamp, so every access token made before it stops working, on every device.
- **Refresh token with rotation.** Each use returns a new refresh token and revokes the old one. Only its SHA-256 hash is in the database. `RevokedAt` is a concurrency token, so when two requests use the same refresh token at the same time, only one gets a new session.
- **Refresh token in an `HttpOnly` cookie.** The API sets the `authdoc_refresh` cookie on every new or renewed session. JavaScript cannot read it, so an XSS bug cannot steal it. `SameSite=Strict` keeps the browser from sending it from another site, so no other site can renew or end a session (CSRF), and the path `/api/auth` keeps it off every other route. It is `Secure` outside development.
- **Reuse detection.** A normal client never sends a used refresh token again, so a rotated token that comes back means someone has a copy. The API then revokes every refresh token of the user and creates a new security stamp, so every session ends, the attacker's too. The answer is still `401 INVALID_REFRESH_TOKEN`, and the log gets a warning with the user id (never the token). Each token keeps the reason it was revoked (`Rotated`, `Logout`, `PasswordChange`, `ReuseDetected`), so a token from a logout or a password change only gets `401` and ends nothing else. Three rules keep the alarm from hurting the real user:
  - **Grace period:** a rotated token that comes back within 10 seconds (`Jwt:RefreshTokenReuseGraceSeconds`) is most likely two tabs or a retried request, so it only gets `401`.
  - **Expired tokens are ignored:** an old token cannot sign the user out after it expires.
  - **Once per token:** each token fires the alarm only once, so one leaked token cannot sign the user out again and again.

### Passwords

- Hashed with PBKDF2 and a random salt (`IPasswordHasher<T>` from ASP.NET Core Identity). The hash format has a version, so the algorithm can change later.
- A password longer than 128 characters is rejected before hashing, so nobody can make the server hash huge texts.
- A sign-in with an unknown email, or with an account that has no password (a Microsoft account), still hashes the password, so the answer takes about the same time and does not tell whether the account exists.

### Sign in with Microsoft

- **The flow runs on the server** (OpenID Connect authorization code flow with PKCE and a client secret). The browser only follows redirects. Microsoft's authorization code, ID token and the client secret never reach the browser and are never written to a log; the log gets only the kind of failure.
- **The ID token is checked even though it comes server to server over HTTPS:** the signature with Microsoft's published keys (read from the OpenID metadata and cached), the audience (the client id), the issuer (`https://login.microsoftonline.com/{tid}/v2.0`, with the token's own tenant id, because the `common` authority serves every tenant), the lifetime and the nonce.
- **`state`, `nonce` and PKCE.** Each attempt has three random values. `state` ties the callback to the attempt (against forged callbacks), the nonce ties the ID token to it (against replayed tokens), and the PKCE verifier means only this server can redeem the code. The attempt lives 10 minutes and works once: it is marked used before Microsoft is called, so a reload or a second tab gets `#error=failed` and creates nothing.
- **Tied to the browser that started it (against login CSRF).** Without this, an attacker could start a sign-in with their own Microsoft account, stop at the callback link or the `#result=` link, and send it to a victim, who would then be signed in to the attacker's account and could upload documents into it. So `start` gives the browser a random cookie (`authdoc_microsoft_signin`: `HttpOnly`, `Secure`, `SameSite=Lax`, path `/api/auth/microsoft`, 10 minutes) and saves only its hash on the attempt. The callback, `exchange` and `link` work only with that cookie; another browser gets `#error=failed` or `400 MICROSOFT_RESULT_INVALID`, and the attempt stays untouched for its own browser. `Lax` still sends the cookie when Microsoft sends the person back, because that is a top-level GET.
- **The person is the tenant id + object id** (`tid` + `oid`), never the email: the email can change, and in some work tenants an administrator can set any email.
- **Only a verified email creates or finds an account ("nOAuth").** A personal account's email is Microsoft's own. A work or school email counts only when the ID token has the claim `xms_edov` = true, which says that the email domain belongs to that tenant. Otherwise anyone could create a tenant, type another person's email and take their account. An unverified email is refused with `#error=email_not_verified`; it never creates an account, because `Email` is unique and the account would take the email from its real owner.
- **An existing account is linked only after its password is proven once.** The same email is not enough. The pending link lives 10 minutes and stops after 5 wrong passwords; the route also has the `login` rate limit.
- **One-time result in the fragment.** The callback hands the browser a one-time code in `#result=`, which is never sent to a server or in a `Referer` header, and the web app removes it from the address at once. Only the SHA-256 hashes of `state` and of the result are in the database. `UsedAt` and `ResultUsedAt` are concurrency tokens, so two requests with the same attempt or result cannot both win.
- **No open redirect.** The callback redirects only to `/sign-in/microsoft#...`; the redirect URI comes from the settings, never from the request.
- **Off without settings.** Without the client id, the client secret and the redirect URI the feature is off, and the API starts normally.

### Authorization

- **Roles (RBAC).** An `Admin` policy protects the user management routes.
- **Owner filter.** Every document query filters by the user id from the token (`ClaimTypes.NameIdentifier`), never from the body or the address. Another user's document answers `404`, so its existence is never revealed.
- **Private files.** Document files are in a private Azure Blob Storage container. They go out only through `GET /api/documents/{id}/file`, after the same owner filter; there is no public or signed link. The storage path is `{ownerId}/{documentId}`, never the name the user gave the file.
- **File checks.** An upload is accepted only when its first bytes are a PDF, JPEG or PNG signature, whatever its name or the `Content-Type` the browser sends, and only up to 10 MB. The file name is cleaned (no folder path, no control characters) before it goes into the `Content-Disposition` header. A download is sent with `Cache-Control: no-store` and `X-Content-Type-Options: nosniff`.
- **GUID ids.** Ids are not sequential, so nobody can guess the next one.
- **Role changes.** Only `PATCH /api/users/{id}/role` changes a role. The last admin check runs in a transaction that locks the admin rows (`UPDLOCK, HOLDLOCK`), so two requests at the same time cannot remove the last two admins.

### Other protections

- **Rate limiting** on sign-up, sign-in, password change and set, the Microsoft start, exchange and link, refresh and logout (see [API reference](api.md#limits)). Behind the Azure proxy it counts each real client IP (see [Development](development.md#client-ip-behind-the-azure-proxy)).
- **Secrets outside the repository:** User Secrets in development, environment variables elsewhere (see [Development](development.md#configuration)).
- **No internal details in errors:** an unexpected exception is logged in one place and answers `500 INTERNAL_ERROR`.
- **Security headers on every response**, from the API and from the web app files:
  - `X-Content-Type-Options: nosniff`: the browser uses the `Content-Type` the server sends and never guesses it from the bytes.
  - `Referrer-Policy: no-referrer`: the site's addresses, which hold document ids, are never sent to other sites.
  - `Content-Security-Policy: frame-ancestors 'none'` and `X-Frame-Options: DENY`: no other site can show Authdoc inside a frame (clickjacking).
  - `Strict-Transport-Security: max-age=31536000` (HSTS), outside development: after one visit the browser uses only HTTPS for a year.
- **Compression only for the web app files.** JavaScript, CSS and `index.html` are compressed (Brotli or gzip). `/api` responses are not: they carry tokens and personal data, and compressing a secret together with text the attacker controls lets an attacker guess it from the response size (the BREACH attack).
- **Frontend:** the access token lives only in memory, and the page loads no fonts, scripts or styles from other servers.

## Known limitations

| Limitation | Impact | Possible solution |
|---|---|---|
| A logout does not end the current JWT | The access token of that device keeps working for up to 15 minutes (its refresh token is already revoked) | A list of revoked token ids |
| The reuse grace period is a small blind spot | If the real user sends a stolen token within 10 seconds after the attacker used it, the alarm does not fire | A shorter `Jwt:RefreshTokenReuseGraceSeconds` (0 turns the grace period off) |
| The refresh token is still in the JSON answers and in the web app's `localStorage` | An XSS bug could read it until the web app uses only the cookie | The web app moves to the `authdoc_refresh` cookie, then the answers stop carrying the token |
| Rate limiting is in memory | It resets on restart and is not shared between instances | A shared store (for example Redis) when the API runs on more than one instance |
| A password sign-up does not verify the email | Anyone can sign up with a password and an email that is not theirs (a Microsoft sign-in has a verified email) | A confirmation link before the first sign-in |
| Sign-up tells whether an email is used | `409 EMAIL_ALREADY_IN_USE` lets anyone test emails | The same answer for every sign-up, and the result by email |
| One database query per authenticated request | A small extra query (by primary key) on every request | A short cache if the load grows |
| The Microsoft client secret expires (at most 2 years) | Sign in with Microsoft stops until a new secret is set; password sign-in keeps working | A reminder before the expiry date, or a federated credential instead of a secret |
| A work account whose tenant does not prove the email domain cannot use Microsoft | `xms_edov` missing or false answers `#error=email_not_verified` | Email and password sign-up |
| A Microsoft-only account depends on its Microsoft account | If the person loses it (for example a work account after leaving the company), they cannot sign in | Set a password on the account page as a second way in |
| A Microsoft-only account confirms its deletion with its email | The email is not a secret, so a stolen access token of such an account could delete it (a password account needs the password) | Ask for a new Microsoft sign-in right before the deletion |
| Tests use an in-memory database | The unique email index and the locks are not tested by a real database | Tests with a real SQL Server (for example Testcontainers) |

## Personal data

Authdoc is a portfolio project with no public environment, and it must not receive real documents from other people. Each user can delete their own account (`DELETE /api/auth/me`), which removes their data, documents and files at once. Real use would still need encryption at rest and a retention policy, as the GDPR (LGPD in Brazil) asks for personal data.
