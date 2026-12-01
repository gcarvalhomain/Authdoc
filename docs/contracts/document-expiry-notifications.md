# Contract: document expiry notifications in the app

Status: **approved** (2026-11-30). B4 and F5 implemented.

This contract is the agreement between the backend part and the frontend part of the expiry notifications. When the code is merged, `docs/api.md` and `docs/frontend.md` describe the real behavior; this file stays as the record of the decisions.

## Why

Authdoc already knows which documents expire soon or are expired: every document has a `status` (see [B2](documents-countries-status-files.md#b2-validity-status)). But the user sees it only by reading every card, page by page. The app should tell the user at once, when they open it, that some documents need attention.

## Scope

| Part | Side | What it delivers | Depends on |
|---|---|---|---|
| B4 | Backend | `GET /api/documents/summary`, and a `status` filter in `GET /api/documents` | nothing |
| F5 | Frontend | An attention card on the Home page, an attention line on the documents list, and the "Needs attention" view of the list | B4 |

The numbers continue the parts of the [first contract](documents-countries-status-files.md) (B1 to B3, F1 to F4).

Out of scope: email, SMS, push notifications and anything with a cost or an external account; scheduled jobs (the App Service has no "Always On", so a background job would not run reliably); a counter in the page header (see Decisions).

## Rules for both sides

- The notice is calculated when the user opens the app. Nothing new is saved in the database.
- The status rule is the one of B2 (`DocumentValidity.Calculate` in `Authdoc/Src/Models/DocumentValidity.cs`): `Expired` before today, `ExpiringSoon` from today to today + 30 days, `Valid` otherwise or without `expiresAt`. "Today" is the date in UTC. Neither side writes the rule again with other numbers.
- Every query filters by the user id from the token: the summary and the filtered list only count and show the user's own documents.
- Every route needs a signed-in user (`Authorization: Bearer <token>`).
- Every error body is `{ "code": "...", "message": "..." }`. The frontend reads `code`, never `message`.
- Folders: the backend changes `Authdoc/`, `Authdoc.Tests/` and `docs/api.md`; the frontend changes `frontend/` and `docs/frontend.md`.

## B4: Backend

### `GET /api/documents/summary`

The numbers of the user's documents by status, and the documents that need attention first.

```json
{
  "total": 10,
  "valid": 7,
  "expiringSoon": 2,
  "expired": 1,
  "needsAttention": [
    { "id": "7c4f...", "country": "ES", "type": "NIE", "name": "NIE card", "expiresAt": "2026-11-20", "status": "Expired", "daysLeft": -10 },
    { "id": "1a2b...", "country": "BR", "type": "CNH", "name": "Driver's license", "expiresAt": "2026-12-09", "status": "ExpiringSoon", "daysLeft": 9 }
  ]
}
```

| Field | Meaning |
|---|---|
| `total`, `valid`, `expiringSoon`, `expired` | Counts of the user's documents; `valid + expiringSoon + expired = total` |
| `needsAttention` | At most **5** documents with status `Expired` or `ExpiringSoon`, the earliest `expiresAt` first (so the longest expired comes first, then the next to expire). Empty when nothing needs attention |
| `daysLeft` | `expiresAt` minus today in days: `0` expires today, a negative number is the days since it expired |

- The items are short on purpose: no number, no description and no file data, because the summary is shown on the Home page and does not need them.
- The route is a literal segment, so ASP.NET Core routing prefers it to `/api/documents/{id}` (a literal segment wins over a parameter). A test proves that `summary` is not read as an id.
- No new error codes: it answers `200`, or `401` without a session.

### `status` filter in `GET /api/documents`

`GET /api/documents?status=Expired&status=ExpiringSoon&page=1&pageSize=10`

- `status` is optional and can repeat. Accepted values: `Valid`, `ExpiringSoon`, `Expired` (any case). Without it, the list is the same as today.
- With `status`, only documents with one of those statuses are listed, **the earliest `expiresAt` first** (a document without `expiresAt` last), so the most urgent comes first. Without `status`, the order stays "oldest first" (`createdAt`).
- The filter runs in the database (date comparisons on `ExpiresAt` with the same limits as B2), so the pagination counts only the filtered documents.
- A value that is not a status: `400 STATUS_INVALID` (new code in `ApiErrors`, under `400`).

### Tests

- Unit: the counts and `needsAttention` around the limits (expired yesterday, expires today, in 30 days, in 31 days, no expiry date), the limit of 5 and the order; the filter for each status and for two at once; another user's documents never counted or listed.
- Integration: `GET /api/documents/summary` returns the counts; `summary` is not read as an id; `?status=Expired` filters and keeps the pagination; `?status=abc` answers `400 STATUS_INVALID`.

## F5: Frontend

### Home page (signed in)

Under the welcome text, a card that shows the state of the vault, from `GET /api/documents/summary`:

```
┌─ Needs attention ──────────────────────────────────┐
│ ● 1 expired   ● 2 expiring soon                      │
│ NIE card            Expired 10 days ago    [Expired] │
│ Driver's license    Expires in 9 days [Expiring soon]│
│ See the documents that need attention →              │
└──────────────────────────────────────────────────────┘
```

- With documents that need attention: the counts with the badges (`danger` for expired, `warning` for expiring soon), up to the 5 items of `needsAttention` (each a link to its edit page), and a link to the "Needs attention" view of the list.
- With documents and none needing attention: one short line, "All your documents are valid." with a `success` badge.
- Without documents: nothing (the first-visit text already invites the user to add one).
- While it loads: a `Spinner`. If the call fails: nothing is shown, so the Home page keeps working without the card.

### Documents list

- Above the cards, when the summary has documents that need attention, a compact line: "1 expired and 2 expiring soon." with a **Show them** link.
- **Show them** opens the "Needs attention" view: `/documents?filter=attention`, which calls `GET /api/documents?status=Expired&status=ExpiringSoon`. The filter lives in the address, like the page number, so a reload or the Back button keeps it. The view has a title ("Needs attention") and a **Show all documents** link back.
- The pagination works in both views. "Add document", Edit and Delete stay as they are; after a delete in the filtered view, the list and the line load again.
- The day texts ("Expires in 9 days", "Expired 10 days ago", "Expires today") come from `daysLeft`; the frontend does not count days itself.

### Dismissing

The notice cannot be dismissed (see Decisions). It goes away by itself when the user updates or deletes the documents, because it is calculated on every visit.

## Merge order and the deploy

Every merge to `main` deploys to production. B4 only adds a route and an optional query value, so it breaks nothing and is merged first. F5 opens its pull request only after the admin confirms the merge of B4.

## Decisions

| Decision | Recommended | Other options, and why not |
|---|---|---|
| Channel | In the app only | Email or SMS: they have a cost or need an external account. Push: needs a service worker and a subscription store |
| When it is calculated | On each visit, by the API | A scheduled job: the App Service has no "Always On" |
| Where the numbers come from | A new route, `GET /api/documents/summary` | The frontend alone: the list is paginated (10 per page), so it would need to load every page to count |
| Where the notice appears | Home card and a line on the list | A counter on "Documents" in the header: every page would call the summary, one more request per navigation. It can come later |
| Click on the notice | The list filtered by status, through `?status=` in the API | A separate page: it would repeat the list, the pagination and the delete |
| Order of the filtered list | Earliest `expiresAt` first | Oldest first: the most urgent could be on page 2 |
| Dismissing | Not possible | A "dismiss" saved in `localStorage` per user, with a signature of the documents that need attention, so it comes back when the set changes. It works, but a notice that hides an expired document defeats its purpose, and it adds state to keep right |
| Saving notifications in the database | Nothing saved | A "notified at" per document: only needed to avoid repeated emails, and there are no emails |
| Route path | `/api/documents/summary` | `/api/document-summary`, like `/api/document-types`: also works; the literal segment is enough here, and a test proves it |
