# Sign in with Microsoft: design

Date: 2026-11-30. Status: waiting for the admin's approval.

## Why

Anyone can sign up today with an email that is not theirs (`docs/security.md`, known limitations). A confirmation code by email was designed on 2026-11-26, but every real email provider either costs money per email or needs an external account, so the admin set it aside. Signing in with Microsoft gives an email that Microsoft already verified, at no cost (an app registration in Microsoft Entra is free and there is no charge per sign-in). It is also a strong portfolio piece: OAuth 2.0, OpenID Connect, PKCE and the validation of a third-party token.

Email and password sign-in stays exactly as it is. Microsoft is a second way in.

## Goals

- A "Sign in with Microsoft" button on the sign-in and sign-up pages. The first Microsoft sign-in creates an Authdoc account; the next ones sign in to it.
- Personal Microsoft accounts (Outlook, Hotmail, Live) and work or school accounts can both sign in.
- An email that already belongs to a password account is linked to Microsoft only after the person proves the password once.
- After the Microsoft step, the user gets a normal Authdoc session (the same access token and refresh token as a password sign-in), so the rest of the app does not change.
- A Microsoft-only account can add a password later.

## Non-goals

- Other providers (Google, GitHub, Apple). The data model must not block them, but they are not built now.
- Connecting or disconnecting Microsoft from the account page of a signed-in user.
- Using Microsoft APIs (Graph, OneDrive). Only the sign-in.
- A federated credential instead of the client secret (possible later).
- The email confirmation code (set aside on 2026-11-30).

## Anti-goals (a failure, even if it works)

- A Microsoft token (ID token, access token, authorization code) reaching the browser or a log.
- Linking a Microsoft sign-in to an existing account because the emails match, without the password ("nOAuth").
- Trusting an email that Microsoft does not mark as verified.
- An open redirect: the flow sending the user to an address that is not inside the app.
- The API failing to start when Microsoft is not configured (local development, tests, or production before the admin's setup). Every merge to `main` deploys.
- Any change to how email and password sign-in works for existing users.

## Decisions taken with the admin

1. Existing password account with the same email: link only after the password is proven once (option B). Not automatic, not refused.
2. Account types: personal and work or school (the `common` authority), with the "nOAuth" care below.
3. Approach C: the API runs the whole OpenID Connect flow on the server; the browser only follows redirects.

## Approaches

| | Approach | Trade-off |
|---|---|---|
| A | The frontend signs in with MSAL.js and sends the Microsoft token to the API | Little code of our own, but a new frontend dependency, Microsoft tokens in the browser, and an extra step against token replay |
| B | The frontend runs PKCE by hand and sends the token to the API | No dependency and no secret, but security-sensitive code in the frontend, and the token still passes through the browser |
| **C (chosen)** | The API redirects to Microsoft, receives the callback, exchanges the code on the server and hands the browser a one-time code for an Authdoc session | Microsoft tokens never reach the browser; state, nonce and the pending link stay on the server; no new package; needs one client secret, renewed at most every 2 years |

C fits the project: the API and the frontend share one address, and the strong part of the project is the .NET backend.

## Design

### The flow

```
[Sign in with Microsoft]  (a plain link, not a fetch)
  → GET /api/auth/microsoft/start
      saves a sign-in attempt: state, nonce, PKCE verifier (10 minutes, one use)
  → 302 to login.microsoftonline.com/common/oauth2/v2.0/authorize
      (code flow, PKCE S256, scopes "openid profile email", state, nonce)
  → the user signs in at Microsoft
  → GET /api/auth/microsoft/callback?code=...&state=...
      finds the attempt by state (once, not expired), exchanges the code at the
      token endpoint with the client secret and the PKCE verifier, validates the
      ID token, decides the case below, saves a one-time result
  → 302 to /sign-in/microsoft#result=<one-time code>   (or #error=<reason>)
  → the React page reads the fragment, clears it from the address,
    POST /api/auth/microsoft/exchange { result }
      case 1 or 2: 200 with a session (the same body as POST /api/auth/login)
      case 3:      409 ACCOUNT_LINK_REQUIRED with the email to show
  → case 3 only: the page asks for the password,
    POST /api/auth/microsoft/link { result, password } → 200 with a session
```

The one-time result goes in the fragment (`#`), because a fragment is never sent to a server and never appears in a `Referer` header. The page removes it from the address at once (`history.replaceState`).

### The three cases after a valid ID token

The Microsoft identity is the pair tenant id + object id (`tid` + `oid` claims), never the email: the email can change, and in some work tenants an administrator can set any email.

1. **The identity is already linked to a user:** sign in to that user.
2. **Not linked, and no user has the email:** create a user with that email, the `name` claim as the name (cut to `User.NameMaxLength`; the part before `@` when there is no name), no password, role `User`, then link the identity and sign in.
3. **Not linked, and a user has the email:** do not link yet. The result is a pending link for that user, valid for 10 minutes. `POST /api/auth/microsoft/link` with the right password links the identity and signs in; a wrong password answers `401 INVALID_CREDENTIALS`, and the pending link stays until it expires. If the existing account has no password (a Microsoft-only account linked to another Microsoft identity), the answer is a clear error, not a link.

Builder's details (calls made while writing, not discussed with the admin):

- A result is used once. `exchange` uses it up in cases 1 and 2. In case 3 it stays alive for `link`, which uses it up on success. After 5 wrong passwords on `link` it stops working, like an expired one.
- The flow always ends on `/documents`. It carries no "return to" address, so there is nothing to turn into an open redirect.
- A later Microsoft sign-in does not change the Authdoc email or name, even if they changed at Microsoft: the identity is the `tid` + `oid` pair.
- In case 3, if the existing account already has another Microsoft identity, the answer is `409 MICROSOFT_ALREADY_LINKED` and nothing is linked.
- The PKCE verifier is stored as it is, because the server must send it to Microsoft. It lives 10 minutes and is deleted after use.

### The email must be verified ("nOAuth")

- Personal accounts (`tid` is `9188040d-6c67-4c5b-b112-36a304b66dad`): the email is Microsoft's own, so it is verified.
- Work or school accounts: the email counts as verified only when the ID token has the optional claim `xms_edov` set to true (the email domain belongs to that tenant). The app registration must ask for this claim (see Setup).
- No email, or an email that is not verified: the sign-in is refused with `#error=email_not_verified` and the page says to use email and password. **Change from the chat:** in the chat, an unverified email still created an account that was never linked. That cannot work, because `Email` is unique on `User`: the account would take the email from its real owner. Refusing is the safe rule.

### Validation of the ID token

With what the project already has (`Microsoft.IdentityModel.Protocols.OpenIdConnect` comes with the JWT bearer package):

- The signing keys come from the `common` v2.0 OpenID metadata, cached with `ConfigurationManager<OpenIdConnectConfiguration>`.
- The audience is the client id. The issuer must be `https://login.microsoftonline.com/{tid}/v2.0`, with the `tid` of the token (with `common`, the issuer is different for each tenant).
- The token must not be expired, and its `nonce` must equal the nonce of the attempt.
- The token comes from the server-to-server exchange over HTTPS, but it is validated anyway.

### Data

- `User.PasswordHash` becomes nullable. `null` means "no password". Email and password sign-in treats a `null` hash like a wrong password (`401 INVALID_CREDENTIALS`, with the same "hash anyway" timing), so it does not tell that the account exists.
- A new table of external logins: user id, provider (`Microsoft`), the provider key (`{tid}:{oid}`), and the creation date. A unique index on provider + key. One user can have one Microsoft identity. Deleting the user deletes the row.
- A short-lived table for the flow: the attempt (state, nonce, PKCE verifier, created, expires, used) and the one-time result (user id or pending link, expires, used). Only hashes of `state` and of the result code are stored. Expired rows are cleaned when new ones are written, so the free database does not grow.
- One migration with a clear PascalCase name. It must be read before the commit (`CLAUDE.md`); no data is lost.

### Routes

| Route | Access | What it does |
|---|---|---|
| `GET /api/auth/microsoft/start` | Public, `login` rate limit | Starts the flow and redirects to Microsoft. Not configured: redirects to `/sign-in/microsoft#error=unavailable` |
| `GET /api/auth/microsoft/callback` | Public | Microsoft comes back here. Every failure redirects to `/sign-in/microsoft#error=<reason>`, never shows a raw error page |
| `POST /api/auth/microsoft/exchange` | Public, `login` rate limit | Body `{ result }`. `200` session, or `409 ACCOUNT_LINK_REQUIRED` with `{ code, message, email }`, or `400 MICROSOFT_RESULT_INVALID` (unknown, used or expired) |
| `POST /api/auth/microsoft/link` | Public, `login` rate limit | Body `{ result, password }`. `200` session, `401 INVALID_CREDENTIALS`, or `400 MICROSOFT_RESULT_INVALID` |
| `POST /api/auth/password/set` | Signed in | Body `{ newPassword, confirmationPassword }`. Only for an account with no password; otherwise `400 PASSWORD_ALREADY_SET`. Same rules as a sign-up password |

`#error` reasons: `cancelled` (the user said no at Microsoft), `unavailable` (not configured), `email_not_verified`, `failed` (anything else; the details go to the log, without tokens or codes).

`UserResponse` gets `hasPassword` and `microsoftConnected`, so the account page can show them. `PUT /api/auth/password` (change password) answers `400 PASSWORD_NOT_SET` for an account with no password.

### Configuration and secrets

| Setting | Where | Secret |
|---|---|---|
| `Authentication:Microsoft:ClientId` | `appsettings.json` | No (it is public) |
| `Authentication:Microsoft:ClientSecret` | User Secrets / app setting `Authentication__Microsoft__ClientSecret` | **Yes** |
| `Authentication:Microsoft:RedirectUri` | `appsettings.Development.json` (`http://localhost:5199/api/auth/microsoft/callback`, through the Vite proxy) and an app setting in Azure | No |

The redirect URI comes from configuration, never from the request's `Host` header. Without a client id or a client secret, the feature is off: the API starts normally and `start` redirects with `#error=unavailable`.

### Setup in Azure (the admin, once, before the merge)

1. Microsoft Entra → App registrations → New: supported accounts "any organizational directory and personal Microsoft accounts"; platform **Web**; redirect URIs: the production URL + `/api/auth/microsoft/callback`, and the localhost one above.
2. Certificates & secrets → a client secret (note the expiry date).
3. Token configuration → optional claims on the ID token: `email` and `xms_edov`.
4. App Service → app settings: the client id, the client secret and the redirect URI.

The PR lists these steps with `az` commands where they exist.

### Frontend

- `LoginPage` and `RegisterPage`: a "Sign in with Microsoft" button (a link to `/api/auth/microsoft/start`), under the form, with a line between them ("or").
- A new route `/sign-in/microsoft`: reads the fragment, removes it from the address, calls `exchange`, then either signs in (to `/documents`), shows the password step for case 3 ("An Authdoc account already uses maria@example.com. Enter its password once to connect Microsoft."), or shows the error with a link back to the sign-in page.
- `AccountPage`: "Microsoft: connected" when it is; "Set a password" instead of "Change password" when the account has no password (a new small page, like the change password page).
- The new error codes get their texts in `errorMessages.ts`.

### Tests

- Unit: the ID token validation with a fake key set and fake metadata (wrong audience, wrong issuer, expired, wrong nonce, unverified email for a work account, verified personal account), the three cases, the link with the right and the wrong password, a used or expired result, a `null` password hash refused by the password sign-in, the set password rules.
- Integration: the Microsoft calls (the token exchange and the metadata) go through one small interface, replaced by a fake in the tests. With it: start → callback → exchange → session; the link case; every `#error`; the API starting without Microsoft settings.
- Manual: a real sign-in needs the app registration. The admin puts the client secret in User Secrets on their machine; it is never typed into chat or committed.

### Pull requests (each one leaves production working)

1. **Backend:** migration, routes, validation, tests, `docs/api.md`, `docs/security.md`, `docs/development.md`. Without the Azure setup the feature stays off, so it can be merged first.
2. **Frontend:** the button, the `/sign-in/microsoft` page, the account page changes, `docs/frontend.md`, the README (feature, security highlight, roadmap). Merged after PR 1 and after the Azure setup, so the button never leads to `#error=unavailable` in production.

## Known limitations (to document)

- The client secret expires (at most 2 years). When it does, Microsoft sign-in stops until a new one is set; password sign-in keeps working.
- A work account whose tenant does not prove the email domain (`xms_edov` missing or false) cannot use Microsoft sign-in.
- A Microsoft-only account cannot sign in if its Microsoft identity is lost, unless it set a password.

## Left to the builder

- Class, table and column names, and the exact JSON field names inside the rules above.
- Whether the attempt and the result live in one table or two.
- The text of the messages, in English.
- The order of the commits, one concern each.
