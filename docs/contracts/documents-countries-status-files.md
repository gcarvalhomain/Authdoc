# Contract: document countries, validity status and files

Status: **approved** (2026-11-29). B1, B2 and B3 implemented.

This contract is the agreement between the backend work and the frontend work. Both sides build against it at the same time, in different worktrees, and meet at the end. When the code is merged, `docs/api.md` and `docs/frontend.md` describe the real behavior; this file stays as the record of the decisions.

## Why

Authdoc is a personal document vault. A user keeps the physical documents and also has them in the app: the data of each document, organized like the physical one, and a copy of the file to download and print again if the original is lost. The app also shows which documents expire soon or are already expired.

## Scope

| Part | Side | What it delivers | Depends on |
|---|---|---|---|
| B1 | Backend | Country and document types, number rules, `GET /api/document-types` | this contract |
| B2 | Backend | Validity `status` in every document | B1 |
| B3 | Backend | Upload, download and removal of one file per document | B2 |
| F1 | Frontend | Visual base: identity, shared components, Home, sign-in pages | nothing |
| F2 | Frontend | Document form with country, type and number help | B1 |
| F3 | Frontend | Documents list as cards, with flag, type label and status badge | B1, B2 |
| F4 | Frontend | File area: upload, download, print, remove | B3 |

Out of scope now: notifications (they get their own contract after B2), check-digit validation (CPF, NIF, DNI letter), reading the country from a photo, sign-in with Microsoft.

## Rules for both sides

- Every route in this contract needs a signed-in user (`Authorization: Bearer <token>`).
- A document of another user answers `404 DOCUMENT_NOT_FOUND`, never `403`. The same goes for its file.
- Every error body is `{ "code": "...", "message": "..." }` (see [Error format](../api.md#error-format)). The frontend reads `code`, never `message`.
- Folders: the backend changes `Authdoc/`, `Authdoc.Tests/` and `docs/api.md`. The frontend changes `frontend/` and `docs/frontend.md`. Neither side edits the folders of the other, so the pull requests do not conflict.

## B1: Countries and document types

### Countries

| Code | Name |
|---|---|
| `BR` | Brazil |
| `PT` | Portugal |
| `ES` | Spain |

The user chooses the country. The app does not detect it.

### Types and number rules

The `type` of a document is now a code from this table, and it must belong to the chosen country. `PASSPORT`, `SOCIAL_SECURITY` and `OTHER` exist in more than one country, with a different rule in each.

| Country | Code | Label | Pattern | Format | Example |
|---|---|---|---|---|---|
| BR | `CPF` | CPF | `^[0-9]{11}$` | 11 digits | `12345678909` |
| BR | `RG` | RG (identity card) | `^[0-9A-Z]{5,14}$` | 5 to 14 letters or digits | `12345678X` |
| BR | `CNH` | CNH (driver's license) | `^[0-9]{11}$` | 11 digits | `01234567890` |
| BR | `PASSPORT` | Passport | `^[A-Z]{2}[0-9]{6}$` | 2 letters and 6 digits | `FZ123456` |
| BR | `VOTER_ID` | Voter ID (título de eleitor) | `^[0-9]{12}$` | 12 digits | `123456789012` |
| BR | `OTHER` | Other | none | Up to 50 characters | none |
| PT | `CITIZEN_CARD` | Citizen card (Cartão de Cidadão) | `^[0-9]{9}[A-Z]{2}[0-9]$` | 9 digits, 2 letters and 1 digit | `123456789ZZ1` |
| PT | `NIF` | NIF (tax number) | `^[0-9]{9}$` | 9 digits | `123456789` |
| PT | `PASSPORT` | Passport | `^[A-Z][0-9]{6}$` | 1 letter and 6 digits | `P123456` |
| PT | `SOCIAL_SECURITY` | NISS (social security) | `^[0-9]{11}$` | 11 digits | `12345678901` |
| PT | `OTHER` | Other | none | Up to 50 characters | none |
| ES | `DNI` | DNI (identity card) | `^[0-9]{8}[A-Z]$` | 8 digits and 1 letter | `12345678Z` |
| ES | `NIE` | NIE (foreigner ID) | `^[XYZ][0-9]{7}[A-Z]$` | X, Y or Z, 7 digits and 1 letter | `X1234567L` |
| ES | `PASSPORT` | Passport | `^[A-Z]{3}[0-9]{6}$` | 3 letters and 6 digits | `PAA123456` |
| ES | `SOCIAL_SECURITY` | NSS (social security) | `^[0-9]{12}$` | 12 digits | `281234567890` |
| ES | `OTHER` | Other | none | Up to 50 characters | none |

The patterns use only the syntax that .NET and JavaScript read the same way, so the frontend can test a number with `new RegExp(pattern)` before it sends the form. The API still checks every number.

### Number normalization

For every type except `OTHER`, the API first removes spaces, dots (`.`), dashes (`-`) and slashes (`/`), turns letters into upper case, and then tests the pattern. The number is saved in this clean form: `123.456.789-09` is saved as `12345678909`. The frontend uses the same steps before its own check.

For `OTHER`, the number is only trimmed, as today, and has at most 50 characters.

### `GET /api/document-types`

Returns the countries and their types, in the order of the table above (`OTHER` last in each country). The frontend builds the form from this answer and does not copy the table.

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

The route is `/api/document-types`, not `/api/documents/types`, because `/api/documents/{id}` would take `types` as an id.

### Changes in create and update

`POST /api/documents` and `PUT /api/documents/{id}` get one new required field, `country`. `type` must be a code of that country. `name` stays required for every type: it is the label the user gives (for example "My passport"), and the form can fill it with the type label as a start.

```json
{
  "country": "BR",
  "type": "CPF",
  "name": "My CPF",
  "number": "123.456.789-09",
  "description": null,
  "issuedAt": "2020-01-15",
  "expiresAt": null
}
```

Validation order (the first error found is returned):

| Order | Code | When |
|---|---|---|
| 1 | `COUNTRY_REQUIRED` | `country` is missing or empty |
| 2 | `COUNTRY_INVALID` | `country` is not `BR`, `PT` or `ES` |
| 3 | `TYPE_REQUIRED` | `type` is missing or empty |
| 4 | `TYPE_INVALID` | `type` is not a code of that country |
| 5 | `NAME_REQUIRED`, `NAME_TOO_LONG` | as today |
| 6 | `NUMBER_REQUIRED` | the number is empty after normalization |
| 7 | `NUMBER_TOO_LONG` | `OTHER` with more than 50 characters |
| 8 | `NUMBER_INVALID` | the number does not match the pattern of the type |
| 9 | `DESCRIPTION_TOO_LONG`, `ISSUED_AT_REQUIRED`, `ISSUED_AT_IN_FUTURE`, `EXPIRES_AT_BEFORE_ISSUED_AT` | as today |

`TYPE_TOO_LONG` is no longer returned: a type is a code now, so `TYPE_INVALID` covers it.

### Existing documents (migration)

Every document saved before B1 gets `country = "BR"` and `type = "OTHER"`. The old free-text type is kept in the description: when the description is empty, it becomes the old type; otherwise it becomes `"<old type> - <description>"`, cut at 500 characters. Numbers are not changed. No data is lost.

## B2: Validity status

Every `DocumentResponse` gets `status`, calculated by the API on each answer (it is not saved):

| `status` | When |
|---|---|
| `Valid` | no `expiresAt`, or `expiresAt` is more than 30 days after today |
| `ExpiringSoon` | `expiresAt` is today or within the next 30 days |
| `Expired` | `expiresAt` is before today |

"Today" is the current date in UTC. So between 21:00 and 24:00 in Brazil (UTC-3) the API already uses the next day. The frontend shows `status` as it comes and does not calculate it again.

## B3: Files

### Limits

| Rule | Value |
|---|---|
| Files per document | 1. A new upload replaces the old file |
| Maximum size | 10 MB (10,485,760 bytes) |
| Accepted files | PDF, JPEG and PNG |
| File name | the original name without its folder path, at most 255 characters |

The API checks the first bytes of the file (the file signature), not only its name or the `Content-Type` that the browser sends. A `.pdf` that is really something else is refused. The saved content type comes from that check.

### `PUT /api/documents/{id}/file`

Body: `multipart/form-data` with one field named `file`. The frontend sends a `FormData` and does not set `Content-Type` itself (the browser adds the boundary).

| Status | Code | When |
|---|---|---|
| `200` | | the file is saved; the body is the updated `DocumentResponse` |
| `400` | `FILE_REQUIRED` | no `file` field, or an empty file |
| `400` | `FILE_TOO_LARGE` | more than 10 MB |
| `400` | `FILE_TYPE_INVALID` | not a PDF, JPEG or PNG |
| `404` | `DOCUMENT_NOT_FOUND` | no such document for this user |

A body much larger than the limit can be cut by the web server before it reaches the API, with a `413` and no JSON body. The frontend checks the size before it sends, so the user sees `FILE_TOO_LARGE` in normal use.

### `GET /api/documents/{id}/file`

| Status | Code | When |
|---|---|---|
| `200` | | the body is the file, with `Content-Type` (for example `application/pdf`) and `Content-Disposition: attachment; filename="..."` |
| `404` | `DOCUMENT_NOT_FOUND` | no such document for this user |
| `404` | `FILE_NOT_FOUND` | the document has no file |

The answer also has `Cache-Control: no-store` and `X-Content-Type-Options: nosniff`.

How the frontend downloads it: the access token lives only in memory, and a plain `<a href>` cannot send the `Authorization` header. So the frontend calls the route with `fetch` and the token (through the same refresh logic as `authRequest`), reads the answer with `response.blob()`, creates a link with `URL.createObjectURL(blob)`, and then either clicks a temporary `<a download="file name">` (download) or opens the link in a new tab (print). It calls `URL.revokeObjectURL` after use.

### `DELETE /api/documents/{id}/file`

| Status | Code | When |
|---|---|---|
| `204` | | the file is removed; the document stays |
| `404` | `DOCUMENT_NOT_FOUND` | no such document for this user |
| `404` | `FILE_NOT_FOUND` | the document has no file |

Deleting a document (`DELETE /api/documents/{id}`) also deletes its file.

### Where files live (backend only)

The frontend does not need this part, but it is part of the decision.

- Azure Blob Storage, in a storage account in **France Central** (the same region as the rest of Authdoc), with one private container. Files are never public: they go out only through `GET /api/documents/{id}/file`, after the owner check.
- The blob name is `{ownerId}/{documentId}`. The name the user gave the file is only saved in the database, never used as a path.
- The code talks to an `IFileStorage` interface. The tests use an in-memory version, local development uses Azurite (the free storage emulator), production uses the real account.
- The connection string is a secret: User Secrets in development, an app setting in Azure. The admin creates the storage account; the B3 pull request lists the steps.

## The document after B1, B2 and B3

`DocumentResponse` (list, get, create, update and upload answers):

```json
{
  "id": "7c4f...",
  "country": "BR",
  "type": "PASSPORT",
  "name": "My passport",
  "number": "FZ123456",
  "description": null,
  "issuedAt": "2022-03-10",
  "expiresAt": "2032-03-09",
  "status": "Valid",
  "file": {
    "fileName": "passport.pdf",
    "contentType": "application/pdf",
    "sizeBytes": 482113,
    "uploadedAt": "2026-12-01T14:30:00Z"
  },
  "createdAt": "2026-12-01T14:00:00Z",
  "updatedAt": "2026-12-01T14:30:00Z"
}
```

| Field | Added in | Notes |
|---|---|---|
| `country` | B1 | `BR`, `PT` or `ES` |
| `type` | B1 | now a code; the frontend shows the `label` from `GET /api/document-types` |
| `status` | B2 | `Valid`, `ExpiringSoon` or `Expired` |
| `file` | B3 | `null` when the document has no file |

## Frontend parts

- **F1, Visual base.** No backend change needed. Colors and fonts stay in `frontend/src/styles/index.css`; new shared components go in `frontend/src/shared/ui/` (for example Card, Badge, Spinner, EmptyState). Home explains the vault in a few lines; the sign-in pages use the new components.
- **F2, Document form.** Loads `GET /api/document-types`. Country select first; the type select shows only the types of that country; the number field shows `format` and `example` and tests `pattern` after the normalization above. `frontend/src/api/types.ts` gets `country`, the new codes and the new error codes; the form error map puts `COUNTRY_*` under country, `TYPE_*` under type and `NUMBER_*` under number.
- **F3, Documents list.** Cards instead of the table: flag or country code, type label, name, number, dates and a status badge (`Valid` green, `ExpiringSoon` amber, `Expired` red, using the existing color variables). Pagination stays as it is.
- **F4, File area.** In each document: "Add file" or "Replace file", "Download", "Print" and "Remove file". It checks size and type before upload, sends `FormData`, and downloads as described in B3. `apiRequest` needs to accept a `FormData` body (without `Content-Type: application/json`) and a way to read a `Blob` answer.

## Merge order and the deploy

Every merge to `main` deploys to production. So:

1. Each frontend part opens its pull request only after the admin confirms the merge of the backend part it depends on. F1 depends on nothing; its pull request opens when the admin says so.
2. **B1 changes the create and update body** (`country` becomes required, `type` must be a code). Between the merge of B1 and the merge of F2, the form in production cannot save documents. F2 should be ready to open right after B1 is merged, so the gap is short. B2 and B3 only add fields and routes, so they break nothing.

## Decisions

| Decision | Chosen | Not chosen, and why |
|---|---|---|
| Document types | A fixed list per country plus `OTHER` | Only a fixed list: the vault could not keep a birth certificate or any other document |
| Country | The user chooses it | Detect it from a photo: too large for this project |
| Number rule | A pattern per type (length, and where letters and digits go) | Only length and character kind: it would accept `ABCDEFGHI` as a DNI. Check digits: left for later |
| Type list in the frontend | Read from `GET /api/document-types` | A copy in the frontend: the two lists would drift apart |
| File storage | Azure Blob Storage (France Central), behind `IFileStorage` | Inside Azure SQL: free, but the database grows with every file and each download uses the free-tier limit |
| Files per document | One, replaced on upload | Several files: front and back fit in one PDF |
| Download | `fetch` with the token, then a `Blob` | A plain link: it cannot send the token. A public or signed link: the file would leave the owner check |
