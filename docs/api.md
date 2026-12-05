# API reference

Base address in development: `http://localhost:5297`. In `Development`, the interactive documentation (Scalar) is at `http://localhost:5297/scalar`.

Every route starts with `/api`. Routes marked **Authenticated** need the header `Authorization: Bearer <token>`.

## First complete flow

```http
### 1. Create an account (no token needed)
POST http://localhost:5297/api/auth/register
Content-Type: application/json

{
  "name": "Maria Silva",
  "email": "maria@example.com",
  "password": "password123",
  "confirmationPassword": "password123"
}

### 2. Sign in with the new user
POST http://localhost:5297/api/auth/login
Content-Type: application/json

{ "email": "maria@example.com", "password": "password123" }

### 3. Add a document (use the token returned in step 2)
POST http://localhost:5297/api/documents
Authorization: Bearer <token>
Content-Type: application/json

{
  "country": "BR",
  "type": "CNH",
  "name": "My driver's license",
  "number": "01234567890",
  "issuedAt": "2024-01-10",
  "expiresAt": "2034-01-10"
}
```

The initial admin signs in the same way, with `admin@system.com` and the password from `SeedData:AdminPassword` (see [Development](development.md#the-first-admin)).

## Endpoints

### Auth

| Method | Route | Access | Description |
|---|---|---|---|
| `POST` | `/api/auth/register` | Public | Creates an account, always with the `User` role |
| `POST` | `/api/auth/login` | Public | Returns the JWT, the refresh token, their expiry times and the user, and sets the refresh token cookie |
| `POST` | `/api/auth/refresh` | Public | Exchanges a valid refresh token (cookie, or `{ "refreshToken": "..." }`) for a new pair of tokens |
| `POST` | `/api/auth/logout` | Public | Revokes the refresh token (cookie, or `{ "refreshToken": "..." }`), deletes the cookie and returns `204` |
| `GET` | `/api/auth/me` | Authenticated | Returns the current user, read from the database |
| `PUT` | `/api/auth/password` | Authenticated | Changes the user's own password and ends every session of the user |
| `POST` | `/api/auth/password/set` | Authenticated | Gives a first password to an account that has none (a Microsoft account): `{ "newPassword", "confirmationPassword" }`, `204` |
| `DELETE` | `/api/auth/me` | Authenticated | Deletes the user's own account, with their documents, files and sessions: `{ "password" }`, or `{ "email" }` for an account without a password, `204` (see [Deleting your own account](#deleting-your-own-account)) |
| `GET` | `/api/auth/microsoft/start` | Public | Starts Sign in with Microsoft and redirects to Microsoft (see [Sign in with Microsoft](#sign-in-with-microsoft)) |
| `GET` | `/api/auth/microsoft/callback` | Public | Microsoft comes back here; it always redirects to `/sign-in/microsoft#result=...` or `#error=...` |
| `POST` | `/api/auth/microsoft/exchange` | Public | Trades the one-time result for a session: `{ "result": "..." }` |
| `POST` | `/api/auth/microsoft/link` | Public | Links Microsoft to an existing account with its password: `{ "result": "...", "password": "..." }` |

### Users

| Method | Route | Access | Description |
|---|---|---|---|
| `GET` | `/api/users?page=1&pageSize=10` | Admin | Lists users with pagination (`pageSize` from 1 to 100) |
| `GET` | `/api/users/{id}` | Admin | Returns one user |
| `PUT` | `/api/users/{id}` | Admin | Updates name and email |
| `PATCH` | `/api/users/{id}/role` | Admin | Changes the role: `{ "role": "Admin" }` or `{ "role": "User" }` |
| `DELETE` | `/api/users/{id}` | Admin | Deletes a user, their documents and the documents' files |

### Documents

Every route works only on the documents of the user in the token. The `Admin` role gives no extra access here.

| Method | Route | Access | Description |
|---|---|---|---|
| `POST` | `/api/documents` | Authenticated | Adds a document and returns `201` with `Location` |
| `GET` | `/api/documents?page=1&pageSize=10` | Authenticated | Lists the user's documents, oldest first (`pageSize` from 1 to 100). With `status` (see below), only the documents with that status, the earliest expiry date first. `search` and `sort` are optional (see [Search and sort](#search-and-sort)) |
| `GET` | `/api/documents/summary` | Authenticated | How many documents are in each status, and up to 5 that need attention |
| `GET` | `/api/documents/{id}` | Authenticated | Returns one document |
| `PUT` | `/api/documents/{id}` | Authenticated | Replaces all the fields of a document |
| `DELETE` | `/api/documents/{id}` | Authenticated | Deletes a document and returns `204` |
| `GET` | `/api/document-types` | Authenticated | Lists the countries and the document types of each one, with the number rule of each type |
| `PUT` | `/api/documents/{id}/file` | Authenticated | Uploads the file of a document (`multipart/form-data`, field `file`) and returns the updated document. A new upload replaces the old file |
| `GET` | `/api/documents/{id}/file` | Authenticated | Downloads the file, as an attachment with its name |
| `DELETE` | `/api/documents/{id}/file` | Authenticated | Removes the file and returns `204`; the document stays |

Body of `POST` and `PUT`:

```json
{
  "country": "BR",
  "type": "CNH",
  "name": "My driver's license",
  "number": "012.345.678-90",
  "description": "Category B",
  "issuedAt": "2024-01-10",
  "expiresAt": "2034-01-10"
}
```

`country` is `BR`, `PT` or `ES`, and `type` is a code of that country. The full list, with the label, pattern, format and example of each type, comes from `GET /api/document-types`; the decisions behind it are in the [contract](contracts/documents-countries-status-files.md#b1-countries-and-document-types).

| Country | Types |
|---|---|
| `BR` | `CPF`, `RG`, `CNH`, `PASSPORT`, `VOTER_ID`, `OTHER` |
| `PT` | `CITIZEN_CARD`, `NIF`, `PASSPORT`, `SOCIAL_SECURITY`, `OTHER` |
| `ES` | `DNI`, `NIE`, `PASSPORT`, `SOCIAL_SECURITY`, `OTHER` |

Answer of `GET /api/document-types` (shortened):

```json
{
  "countries": [
    {
      "code": "BR",
      "name": "Brazil",
      "types": [
        { "code": "CPF", "label": "CPF", "pattern": "^[0-9]{11}$", "format": "11 digits", "example": "12345678909" },
        { "code": "OTHER", "label": "Other", "pattern": null, "format": "Up to 50 characters", "example": null }
      ]
    }
  ]
}
```

A document in every answer (create, get, list and update):

```json
{
  "id": "7c4f2b1e-0d3a-4f6b-9a51-2e8c1d0b7a44",
  "country": "BR",
  "type": "CNH",
  "name": "My driver's license",
  "number": "01234567890",
  "description": "Category B",
  "issuedAt": "2024-01-10",
  "expiresAt": "2034-01-10",
  "status": "Valid",
  "file": {
    "fileName": "cnh.pdf",
    "contentType": "application/pdf",
    "sizeBytes": 482113,
    "uploadedAt": "2026-11-29T14:30:00Z"
  },
  "createdAt": "2026-11-29T14:00:00Z",
  "updatedAt": "2026-11-29T14:30:00Z"
}
```

`file` is `null` when the document has no file.

Upload from the command line (the same body that a browser `FormData` sends):

```bash
curl -X PUT http://localhost:5297/api/documents/<id>/file \
  -H "Authorization: Bearer <token>" \
  -F "file=@cnh.pdf"
```

## Business rules

### Accounts

- The email must be valid (any domain) and unique. It is trimmed and lowercased before it is validated, searched or saved.
- The name is required, with at most 100 characters, and it is trimmed.
- The password has 8 to 128 characters, cannot be only spaces, and is confirmed on sign-up and on a password change.
- A password longer than 128 characters is never hashed. It gets the same answer as a wrong password (`401 INVALID_CREDENTIALS` on sign-in, `400 CURRENT_PASSWORD_INCORRECT` on a password change).
- Sign-up always creates a `User`. A role sent in the body is ignored, and the update route cannot change the role.
- Only `PATCH /api/users/{id}/role` changes a role. An admin cannot change their own role or delete their own user, and the last admin cannot be demoted or deleted.
- An account created by Sign in with Microsoft has no password. The password sign-in answers it like a wrong password (`401 INVALID_CREDENTIALS`, after the same hashing time), and a password change answers `400 PASSWORD_NOT_SET`. `POST /api/auth/password/set` gives it a first password, with the sign-up rules, as a second way in (`400 PASSWORD_ALREADY_SET` when it already has one).
- Every user in an answer has `hasPassword` and `microsoftConnected`, so a client can show "Set a password" or "Change password".

### Deleting your own account

- `DELETE /api/auth/me` deletes the user, every document, every file in the storage and every session. Every token of the user stops working at once (`401`), and the email is free for a new sign-up.
- The person must prove that the account is theirs, so a stolen access token alone cannot delete it:
  - an account with a password sends the password: `400 CURRENT_PASSWORD_REQUIRED` without it, `400 CURRENT_PASSWORD_INCORRECT` when it is wrong (the email alone is not accepted);
  - an account without a password (a Microsoft account) sends its own email, trimmed and lowercased like any email: `400 CONFIRMATION_EMAIL_INCORRECT` when it is missing or different.
- The last admin cannot delete their account (`409 LAST_ADMIN`).
- An admin deletes other users with `DELETE /api/users/{id}`, which also deletes their files. The files go after the database: a storage failure can leave a file that nobody can reach, never a user without their files.

### Sessions

- The JWT lives for 15 minutes. The refresh token lives for 7 days, works only once (each use returns a new one) and is stored only as a SHA-256 hash.
- Logout revokes only the refresh token that was sent; the other sessions stay active. It always answers `204`, so it does not tell whether a token exists.
- A password change revokes every refresh token of the user and makes every older JWT stop working.
- **Refresh token cookie.** Sign-in, refresh and the Microsoft `exchange` and `link` also put the refresh token in the `authdoc_refresh` cookie: `HttpOnly`, `Secure` (not on `http://localhost` in development), `SameSite=Strict`, path `/api/auth`, and it expires with the refresh token. Refresh and logout read the cookie first and use the body only when there is no cookie, so a client without cookies (curl, Scalar) still sends `{ "refreshToken": "..." }`. Their body is optional. Neither cookie nor body answers `400 REFRESH_TOKEN_REQUIRED`.
- The cookie is deleted by logout (always), by a password change, and by a refresh that answers `401`, because the token it holds is then dead.
- For now the JSON answers still have `refreshToken`, for clients that do not use the cookie yet. It will leave the answers once the web app uses only the cookie.
- A used refresh token that comes back is treated as stolen: every session of the user ends (all refresh tokens and all JWTs), and the answer is `401 INVALID_REFRESH_TOKEN`. This alarm does not fire within 10 seconds after the token was used (two tabs or a retry), for an expired token, or a second time for the same token.
- A role change or a user deletion works at once: the next request with an old token gets `401 UNAUTHORIZED`.

### Sign in with Microsoft

Personal Microsoft accounts (Outlook, Hotmail, Live) and work or school accounts can sign in. The API runs the whole OpenID Connect flow; Microsoft's tokens never reach the browser.

1. The web app's button is a plain link to `GET /api/auth/microsoft/start`. The API saves a sign-in attempt (10 minutes, one use) and redirects to Microsoft.
2. Microsoft sends the person back to `GET /api/auth/microsoft/callback`. The API trades the code for an ID token server to server, checks it, and redirects to `/sign-in/microsoft#result=<one-time code>`.
3. The web app reads the code from the address and calls `POST /api/auth/microsoft/exchange`. The answer is one of three cases:
   - **The Microsoft account is already linked:** `200` with a session, the same body as `POST /api/auth/login`.
   - **New Microsoft account, email not used:** an account is created (no password, role `User`, the Microsoft name or the part of the email before `@`), linked, and `200` with a session.
   - **The email belongs to an account that is not linked:** `409` with the email, and nothing is linked yet:

     ```json
     { "code": "ACCOUNT_LINK_REQUIRED", "message": "An account already uses this email. Enter its password once to connect Microsoft", "email": "maria@example.com" }
     ```

4. Only in the third case: `POST /api/auth/microsoft/link` with the same result and the account's password links Microsoft and answers `200` with a session.

Rules:

- Every step runs in the browser that started it: `start` sets an `HttpOnly` cookie, and the callback, `exchange` and `link` need it (the web app's `fetch` sends it on its own, because it is the same site). A callback or a result opened in another browser answers `#error=failed` or `400 MICROSOFT_RESULT_INVALID`. See [Security](security.md#sign-in-with-microsoft).
- The one-time result lives 10 minutes and works once. `exchange` uses it in the first two cases; in the third it stays for `link`, which uses it on success. After 5 wrong passwords it stops working. An unknown, used or expired result answers `400 MICROSOFT_RESULT_INVALID`.
- A wrong password on `link` answers `401 INVALID_CREDENTIALS`. When the account with that email is already linked to another Microsoft account, `exchange` (and `link`) answer `409 MICROSOFT_ALREADY_LINKED` at once, without asking for a password, and nothing is linked.
- The Microsoft account is identified by its tenant and object ids, never by its email. A later sign-in does not change the Authdoc email or name, even if they changed at Microsoft.
- The email is compared in lowercase, so `Maria@Outlook.com` finds `maria@outlook.com`.
- The callback always redirects to `/sign-in/microsoft` with one of these reasons when it fails: `#error=cancelled` (the person said no at Microsoft), `#error=unavailable` (the feature is not configured), `#error=email_not_verified` (Microsoft did not prove the email, see [Security](security.md#sign-in-with-microsoft)), or `#error=failed` (anything else; the details go to the log). The redirect never carries another address.
- Without the `Authentication:Microsoft` settings the feature is off: `start` redirects to `#error=unavailable`, and everything else works (see [Development](development.md#sign-in-with-microsoft)).

### Documents

- A document belongs to the user in the token. An owner id in the body is ignored.
- Another user's document answers `404`, the same as a document that does not exist.
- Country, type, name and number are required, and the description is optional (at most 500). The name is the user's own label, at most 100 characters. Text fields are trimmed, and a blank description is saved as `null`.
- The country is chosen by the user, and the type must belong to that country (`DNI` with `BR` answers `TYPE_INVALID`). Codes are accepted in any case: `br` is saved as `BR`.
- For every type except `OTHER`, the API removes spaces, dots, dashes and slashes from the number, turns letters into upper case, and checks the pattern of the type: `123.456.789-09` is saved as `12345678909`, and a number out of the pattern answers `NUMBER_INVALID`. Check digits are not validated.
- `OTHER` keeps the number as typed (trimmed), at most 50 characters (`NUMBER_TOO_LONG`). It is the type for any document not in the list, like a birth certificate.
- The checks run in this order, and the first error is returned: `COUNTRY_REQUIRED`, `COUNTRY_INVALID`, `TYPE_REQUIRED`, `TYPE_INVALID`, the name codes, `NUMBER_REQUIRED`, `NUMBER_TOO_LONG`, `NUMBER_INVALID`, then the description and date codes.
- Documents saved before countries existed became `BR` + `OTHER`; their old free-text type is at the start of the description.
- The issue date is required and cannot be in the future (one day of tolerance covers clients ahead of UTC).
- The expiry date is optional. When it is sent, it must be after the issue date. An expired document can still be added.
- `status` is calculated on every answer and never saved: `Expired` when the expiry date is before today, `ExpiringSoon` when it is today or within the next 30 days, and `Valid` otherwise (also when there is no expiry date). "Today" is the date in UTC, so from 21:00 in Brazil (UTC-3) the API already counts the next day.

### Expiry summary and status filter

`GET /api/documents/summary` answers:

```json
{
  "total": 5,
  "valid": 2,
  "expiringSoon": 2,
  "expired": 1,
  "needsAttention": [
    { "id": "3ea7...", "country": "BR", "type": "PASSPORT", "name": "My passport", "expiresAt": "2026-11-29", "status": "Expired", "daysLeft": -1 },
    { "id": "729b...", "country": "PT", "type": "NIF", "name": "NIF", "expiresAt": "2026-11-30", "status": "ExpiringSoon", "daysLeft": 0 }
  ]
}
```

- The counts use the same rule as `status`, and `valid + expiringSoon + expired = total`.
- `needsAttention` has at most 5 documents that are `Expired` or `ExpiringSoon`, the earliest expiry date first. Its items are short on purpose: no number, description or file.
- `daysLeft` is the expiry date minus today in days: `0` expires today, a negative number is the days since it expired.
- `GET /api/documents?status=Expired&status=ExpiringSoon` lists only the documents with one of those statuses. `status` can repeat, accepts `Valid`, `ExpiringSoon` and `Expired` in any case, and answers `400 STATUS_INVALID` for any other value (also a number). With `status`, the order is the earliest expiry date first, and documents without one come last; the pagination counts only the filtered documents.
- Nothing is saved: the summary and the filter are calculated on every request. The decisions are in the [contract](contracts/document-expiry-notifications.md).

### Search and sort

`GET /api/documents?search=passport&sort=expiry&page=1&pageSize=10`

- `search` finds the documents whose name, number or description contains the text, ignoring case. It is trimmed; an empty text is no search, and more than 100 characters answers `400 SEARCH_TOO_LONG`.
- Numbers are saved without separators, so the number also matches the text without spaces, dots, dashes and slashes: `123.456.789-09` finds `12345678909`. An `OTHER` document keeps its number as typed, and a plain search finds it too.
- `sort` accepts, in any case: `created` (oldest first), `newest` (newest first), `name` (A to Z) or `expiry` (earliest expiry date first, documents without one last). Any other value answers `400 SORT_INVALID`. Without `sort`, the order is `expiry` with `status` and `created` without it.
- `search`, `sort`, `status` and the pagination work together: only documents that match `search` and `status` are counted and listed, in the `sort` order. A document id is the last criterion of every order, so a document never shows on two pages.

### Document files

- A document has at most one file: PDF, JPEG or PNG, up to 10 MB. Front and back go together in one PDF. A new upload replaces the old file.
- The type comes from the first bytes of the file (its signature), not from its name or from the `Content-Type` sent by the browser. A program renamed to `scan.pdf` answers `FILE_TYPE_INVALID`.
- The upload checks run in this order: `FILE_REQUIRED` (not `multipart/form-data`, no `file` field, or an empty file), `FILE_TOO_LARGE`, `FILE_TYPE_INVALID`, then `DOCUMENT_NOT_FOUND`.
- The file name loses any folder path (`C:\fakepath\scan.pdf` becomes `scan.pdf`) and control characters, and is cut at 255 characters, keeping the extension. Without a name, it becomes `document.pdf` (or `.png`, `.jpg`).
- The download needs the token like any other route, so a browser downloads it with `fetch`, not with a plain link. It answers `FILE_NOT_FOUND` when the document has no file.
- Deleting a document also deletes its file.

### Limits

- Sign-up, sign-in, password change, setting a password, deleting your own account and the Microsoft `start`, `exchange` and `link`: 5 requests per minute per IP. Refresh and logout: 30. Above that, the answer is `429`.
- File upload: one file of at most 10 MB per request.

## Error format

Every error answer has the same shape, with a stable `code` for the client and a readable `message`:

```json
{ "code": "EMAIL_INVALID", "message": "Email is invalid" }
```

| Status | Codes |
|---|---|
| `400` | `INVALID_REQUEST`, `NAME_REQUIRED`, `NAME_TOO_LONG`, `EMAIL_REQUIRED`, `EMAIL_INVALID`, `PASSWORD_REQUIRED`, `PASSWORD_TOO_SHORT`, `PASSWORD_TOO_LONG`, `PASSWORDS_DO_NOT_MATCH`, `ROLE_INVALID`, `CANNOT_CHANGE_OWN_ROLE`, `CANNOT_DELETE_OWN_USER`, `CURRENT_PASSWORD_REQUIRED`, `CURRENT_PASSWORD_INCORRECT`, `NEW_PASSWORD_SAME_AS_CURRENT`, `PASSWORD_ALREADY_SET`, `PASSWORD_NOT_SET`, `CONFIRMATION_EMAIL_INCORRECT`, `MICROSOFT_RESULT_INVALID`, `REFRESH_TOKEN_REQUIRED`, `PAGE_INVALID`, `PAGE_SIZE_INVALID`, `SEARCH_TOO_LONG`, `SORT_INVALID`, `STATUS_INVALID`, `COUNTRY_REQUIRED`, `COUNTRY_INVALID`, `TYPE_REQUIRED`, `TYPE_INVALID`, `NUMBER_REQUIRED`, `NUMBER_TOO_LONG`, `NUMBER_INVALID`, `DESCRIPTION_TOO_LONG`, `ISSUED_AT_REQUIRED`, `ISSUED_AT_IN_FUTURE`, `EXPIRES_AT_BEFORE_ISSUED_AT`, `FILE_REQUIRED`, `FILE_TOO_LARGE`, `FILE_TYPE_INVALID` |
| `401` | `INVALID_CREDENTIALS`, `INVALID_REFRESH_TOKEN`, `UNAUTHORIZED` |
| `403` | `FORBIDDEN` |
| `404` | `USER_NOT_FOUND`, `DOCUMENT_NOT_FOUND`, `FILE_NOT_FOUND` |
| `409` | `EMAIL_ALREADY_IN_USE`, `LAST_ADMIN`, `ACCOUNT_LINK_REQUIRED` (its body also has `email`), `MICROSOFT_ALREADY_LINKED` |
| `429` | `TOO_MANY_REQUESTS` |
| `500` | `INTERNAL_ERROR` |

The codes live in `Authdoc/Src/Responses/ApiErrors.cs`. An unexpected exception is logged in one place (`GlobalExceptionHandler`) and answers `500 INTERNAL_ERROR`, without internal details.
