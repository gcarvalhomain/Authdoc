# Frontend

The web app is in `frontend/`: React 19, TypeScript, Vite and React Router, with plain CSS and no UI library.

## Running

Start the API first (see [Development](development.md#running)), then:

```bash
cd frontend
npm install
npm run dev
```

The app opens at `http://localhost:5173`.

| Command | What it does |
|---|---|
| `npm run dev` | Development server with hot reload |
| `npm run build` | Checks the types and builds the production files into `frontend/dist/` |
| `npm run lint` | Runs the linter (oxlint) |
| `npm run preview` | Serves the production build locally |

## Pages

The routes are in `frontend/src/app/App.tsx`.

| Route | Access | Page |
|---|---|---|
| `/` | Public | Home: what the vault does, an example of documents with their status, and links to create an account or sign in (or to the documents and the account, when signed in) |
| `/login` | Public | Sign in. After it, the page the user tried to open, or `/account` |
| `/register` | Public | Create an account. After it, the sign-in page opens with the email filled in |
| `/account` | Signed in | My account: name, email, role and sign-up date, and a "Change password" link |
| `/account/password` | Signed in | Change password. After it, the sign-in page opens with "Your password was changed" |
| `/documents` | Signed in | My documents: 10 per page, as cards with the validity status, and Edit and Delete in each card. `?filter=attention` shows only the documents that need attention |
| `/documents/new` | Signed in | Add a document |
| `/documents/:id/edit` | Signed in | Edit a document |
| any other | Public | Page not found |

### Home

- A signed-in user sees "Welcome back, {name}" only when the page knows that the person was here before: the account was created before today, or this browser already showed the Home page to this user. Otherwise it is the first visit, and the page says "Welcome, {name}".
- The text under the title invites the user to add the first document only when they have none. The page knows it from `GET /api/documents/summary` (`total`), so a first visit with documents (for example, in a new browser) does not ask for "your first document". While the summary loads, or when it fails, the first visit decides the text.
- The mark is `authdoc.homeSeen.{userId}` in `localStorage` (`frontend/src/pages/welcome.ts`), one per user, so two people who share a browser do not mix. It holds no personal data. The text is decided when the page opens, so it does not change while the person reads it.
- The API does not keep the last sign-in, so this is the best the frontend can tell. A `lastSignInAt` from the API would make it exact.
- Under the welcome text, the "Needs attention" card (`frontend/src/features/documents/ExpirySummaryCard.tsx`) shows the state of the vault from `GET /api/documents/summary`: the counts with their badges, up to 5 expired or expiring soon documents (the earliest expiry date first, each a link to its edit page) and a link to the "Needs attention" view of the list. When every document is valid, it is one line: "All your documents are valid.". Without documents, or when the call fails, the card is not shown, and the Home page works as before.
- The notice is calculated by the API on every visit, so there is nothing to dismiss: it goes away when the documents are updated or deleted. The day texts ("Expires in 9 days", "Expired 10 days ago", "Expires today") come from `daysLeft` of the API; the frontend never counts days. Save or Cancel on an edit page opened from the card goes to the "Needs attention" view.

### My documents

- The page number is in the address (`/documents?page=2`), so a reload or the Back button keeps the page. A wrong value opens page 1.
- Each document is a card: the country code, the type label, the status badge, the name, the number and the two dates. The cards are in one column on a phone and two on a wider screen.
- The status comes from the API and is shown as it comes: `Valid` in green, `ExpiringSoon` as "Expiring soon" in amber, `Expired` in red. The text always says the status, so the color is never the only signal.
- The type label ("Passport" instead of `PASSPORT`) and the country name come from `GET /api/document-types`. The list does not wait for that call: while it loads, or when it fails, the card shows the codes. A screen reader reads the country name, not the code.
- The page shows a spinner while it loads, a message with "Add your first document" when there are no documents, and the error with a "Try again" button when the call fails.
- Dates without a time (`issuedAt`, `expiresAt`) are shown in UTC. Read as local time, `"2026-11-01"` would show as Oct 31 in Brazil (UTC-3).
- Delete asks inside the card ("Delete this document?") first. After it, the list loads again with "Document deleted."; when the last document of a page is deleted, the page before opens.
- When some documents need attention, a compact amber line above the cards says so ("1 expired and 2 expiring soon.") with a **Show them** link. The counts come from `GET /api/documents/summary` and load again after a delete. When that call fails, the line is not shown.
- **Show them** opens the "Needs attention" view, `/documents?filter=attention`, which calls `GET /api/documents?status=Expired&status=ExpiringSoon`: the most urgent first, with the title "Needs attention" and a **Show all documents** link. The filter is in the address with the page (`?filter=attention&page=2`), so a reload, the Back button and the pagination keep it. Any other `filter` value shows all the documents. With nothing left to show, the view says "Nothing needs attention".

### Add and edit

- Both pages use one form (`frontend/src/features/documents/DocumentForm.tsx`). It first loads the countries and their types from `GET /api/document-types` (with "Try again" when the call fails), so the frontend keeps no copy of the list.
- The fields are Country, Type, Name, Number, the two dates and the description. Country and Type are lists (the shared `Select` component), and Type shows only the types of the chosen country. A new country keeps the type only when that country has it too.
- Choosing a type fills an empty name with its label ("Passport"). The user can change it, and a name the user typed is never replaced.
- The Number field shows the format and an example of the type ("11 digits · Example: 12345678909"). Before it sends the form, the page cleans the number like the API (no spaces, dots, dashes or slashes, and upper case letters; `OTHER` is only trimmed) and tests the pattern of the type, so a wrong number shows its error at once. The number is sent as typed, and the API saves the clean form.
- Documents saved before countries existed open as Brazil and Other.

### The file of a document

- The edit page has a **File** card under the form (`DocumentFileArea.tsx`). Each action talks to the API at once; it is not part of "Save changes", and the form keeps any text the user typed.
- Without a file: "No file yet" and **Add file**. With a file: its name, size and date, and **Download**, **Print**, **Replace file** and **Remove file**. Remove asks first ("Remove this file? The document stays.").
- Before an upload, the page checks the size (at most 10 MB, and not empty) and the type the browser gives (PDF, JPEG or PNG), so the user sees the error at once. The API checks the first bytes of the file, so a renamed file still answers `FILE_TYPE_INVALID`. A `413` with no JSON (a body cut by the web server) becomes `FILE_TOO_LARGE`.
- The download needs the token, so a plain link cannot work. The page calls the route with `fetch` (`responseType: 'blob'` in `apiRequest`), makes a temporary address with `URL.createObjectURL`, and clicks a hidden link with the file name. **Print** opens a new tab during the click (a tab opened after an `await` would be blocked as a pop-up) and shows the file there, with the browser's own Print button. The temporary addresses are freed afterwards.
- An upload sends a `FormData`. `apiRequest` then leaves `Content-Type` out, so the browser writes `multipart/form-data` with its boundary.
- A new document gets its file on the edit page, after it is saved. Each card in the list shows the file name and size, or "No file".
- Each validation error of the API shows under its field (`COUNTRY_*` under Country, `TYPE_*` under Type, `NUMBER_*` under Number). The fields also stop at the API size limits; the API still checks them.
- After a save, the list opens with "Document added." or "Document updated.".
- A document that does not exist or belongs to another user shows "This document does not exist or was deleted.".

## How it talks to the API

- The API has no CORS setup, so the browser never calls it directly. In development, Vite forwards every `/api` request to `http://localhost:5297` (`frontend/vite.config.ts`). In production the API serves the built frontend itself, so both share one address (see [Development](development.md#frontend-in-production)).
- Every call goes through `apiRequest` (`frontend/src/api/client.ts`). A failure becomes an `ApiError` with the HTTP status and the API `code` (see [Error format](api.md#error-format)). The client adds two codes of its own: `NETWORK_ERROR` (the API could not be reached) and `UNKNOWN_ERROR` (an answer that is not in the API format).
- `shared/errors/errorMessages.ts` turns a code into the text for the user, and `formErrors.ts` decides which field of a form shows it. On the sign-in page, `INVALID_CREDENTIALS` always shows at the top, so the page does not tell whether the email or the password is wrong.

## Session

The session code is in `frontend/src/api/session.ts` (the tokens) and `frontend/src/features/auth/` (the React side).

| Part | Where it lives | Why |
|---|---|---|
| Access token (JWT) | Only in memory | It lives for one hour, so losing it on a reload is fine |
| Refresh token | `localStorage` | After a reload, the app exchanges it for new tokens, so the user stays signed in |
| Signed-in user | `AuthContext` (React Context) | Every page reads it with `useAuth()` |

- **Automatic refresh:** when a call gets `401 UNAUTHORIZED`, the app refreshes the tokens and sends the call once more. Only one refresh runs at a time, in all the tabs together, because the API accepts each refresh token only once: a Web Lock (`navigator.locks`) lets one tab refresh while the others wait, and a tab that waited reads the new token from `localStorage`.
- **Session ended:** when the API rejects the refresh token, the app forgets the tokens and opens the sign-in page with "Your session has ended".
- **Sign out:** the app forgets the tokens at once and calls `POST /api/auth/logout`. The other devices stay signed in.
- **Password change:** the API ends every session of the user, so the app signs out and asks for a new sign-in.
- **Protected pages:** `RequireAuth` sends a user without a session to the sign-in page, and back to the same page after the sign-in.
- **Known limitation:** any script on the page can read `localStorage`, so an XSS bug could steal the refresh token. A browser without Web Locks (or a page that is not https) refreshes without the lock, so two tabs that refresh together can sign one of them out. See [Security](security.md#known-limitations).

## Structure

```
frontend/
├── index.html
├── vite.config.ts      # Dev server and /api forward
└── src/
    ├── main.tsx              # Entry point, with the router and the session provider
    ├── app/                  # App.tsx: the routes
    ├── styles/               # index.css: the visual identity (colors, fonts, sizes and spacing as CSS variables)
    ├── api/                  # HTTP only: client.ts (apiRequest), session.ts (tokens), types.ts (the API DTOs)
    ├── features/             # One folder per feature: its API calls, pages, components and CSS
    │   ├── auth/             # Sign in, sign up, account, password, and the session in React (AuthContext, AuthProvider, RequireAuth)
    │   └── documents/        # List, add, edit and delete documents
    ├── pages/                # Pages of no feature: Home, Not found
    └── shared/
        ├── ui/               # Shared components: Alert, Badge, Button, Card, EmptyState, Input, PageLayout, Select, Spinner, TextArea
        └── errors/           # The text for each error code, and the field of a form that shows it
```

The imports go in one direction: `app` → `features` and `pages` → `shared` and `api`. A feature does not import another feature; the only exception is `features/auth/AuthContext.ts`, because the whole app reads the signed-in user (for example, `PageLayout` shows the name). Code that two features need goes to `shared/`.

## Visual identity

The colors, fonts, sizes, spacing and shadows are CSS variables in `frontend/src/styles/index.css`. A component uses the variables, never a color of its own, so a change in that file changes the whole app.

- **Fonts:** only system fonts, so the page loads nothing from the internet.
- **Logo:** a shield with a keyhole, drawn as an SVG in `PageLayout`, in `--color-primary`.
- **Status colors:** `Badge` has the variants `success` (green), `warning` (amber) and `danger` (red), for the validity status of a document, and `neutral` (grey). Amber text uses `--color-warning-text`, because `--color-warning` is too light for small text. The text of a badge always says the meaning, so the color is never the only signal.
- **Keyboard:** every element shows an outline (`--focus-ring`) when it has the keyboard focus.
- **Less motion:** `Spinner` stops turning when the system asks for reduced motion.
