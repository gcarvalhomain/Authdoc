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
| `npm test` | Runs the unit tests once (Vitest) |
| `npm run preview` | Serves the production build locally |

The unit tests sit next to the code they test, as `*.test.ts` (for example `features/documents/documentHelpers.test.ts`). They cover the pure functions: the code that turns values into other values, with no page, no network and no browser, so they run in Node in under a second.

## Pages

The routes are in `frontend/src/app/App.tsx`.

| Route | Access | Page |
|---|---|---|
| `/` | Public | Home: what the vault does, an example of documents with their status, and links to create an account or sign in (or to the documents and the account, when signed in) |
| `/login` | Public | Sign in with email and password, or with Microsoft. After it, the page the user tried to open, or `/account` |
| `/register` | Public | Create an account, or sign in with Microsoft. After it, the sign-in page opens with the email filled in |
| `/sign-in/microsoft` | Public | Where Microsoft sends the person back: finishes the sign-in, asks for the password of an account that already uses the email, or shows why it failed (see [Sign in with Microsoft](#sign-in-with-microsoft)) |
| `/account` | Signed in | My account: name, email, role, sign-up date and "Microsoft: Connected" when the account has it, a "Change password" link (or "Set a password" for an account without one), and a red "Delete account" area at the end |
| `/account/password` | Signed in | Change password. After it, the sign-in page opens with "Your password was changed" |
| `/account/password/set` | Signed in | Set a first password, for an account made with Microsoft. After it, "My account" opens with "Your password was set"; the session goes on |
| `/account/delete` | Signed in | Delete account: asks for the password (or the email, for an account without one), then deletes the account and opens the home page with "Your account was deleted" (see [Delete account](#delete-account)) |
| `/documents` | Signed in | My documents: 10 per page, as cards with the validity status, and Edit and Delete in each card. A search box and a sort order above the cards. `?filter=attention` shows only the documents that need attention |
| `/documents/new` | Signed in | Add a document |
| `/documents/:id/edit` | Signed in | Edit a document |
| `/admin/users` | Admin | Users: every account, 10 per page, with Edit, Make admin or Make user, and Delete (see [Admin area](#admin-area)) |
| `/admin/users/:id/edit` | Admin | Edit the name and the email of a user |
| any other | Public | Page not found |

- **Tab title:** every page calls `usePageTitle` (`shared/ui/usePageTitle.ts`), so the browser tab shows the page and the app name, for example "My documents · Authdoc". The home page shows only "Authdoc".
- **Error page:** `ErrorBoundary` (`app/ErrorBoundary.tsx`) wraps the routes. When a page throws an error while it draws, it shows "Something went wrong" with "Reload the page" and "Go to the home page", instead of a blank screen. A new address (a link or Back) clears it. Errors of API calls do not reach it: the pages show those as messages.

### Home

- A signed-in user sees "Welcome back, {name}" only when the page knows that the person was here before: the account was created before today, or this browser already showed the Home page to this user. Otherwise it is the first visit, and the page says "Welcome, {name}".
- The text under the title invites the user to add the first document only when they have none. The page knows it from `GET /api/documents/summary` (`total`), so a first visit with documents (for example, in a new browser) does not ask for "your first document". While the summary loads, or when it fails, the first visit decides the text.
- The mark is `authdoc.homeSeen.{userId}` in `localStorage` (`frontend/src/pages/welcome.ts`), one per user, so two people who share a browser do not mix. It holds no personal data. The text is decided when the page opens, so it does not change while the person reads it.
- The API does not keep the last sign-in, so this is the best the frontend can tell. A `lastSignInAt` from the API would make it exact.
- Under the welcome text, the "Needs attention" card (`frontend/src/features/documents/ExpirySummaryCard.tsx`) shows the state of the vault from `GET /api/documents/summary`: the counts with their badges, up to 5 expired or expiring soon documents (the earliest expiry date first, each a link to its edit page) and a link to the "Needs attention" view of the list. When every document is valid, it is one line: "All your documents are valid.". Without documents, or when the call fails, the card is not shown, and the Home page works as before.
- The notice is calculated by the API on every visit, so there is nothing to dismiss: it goes away when the documents are updated or deleted. The day texts ("Expires in 9 days", "Expired 10 days ago", "Expires today") come from `daysLeft` of the API; the frontend never counts days. Save or Cancel on an edit page opened from the card goes to the "Needs attention" view.

### Delete account

- "My account" ends with a "Delete account" area, with a red border, apart from the other actions. Its button only opens `/account/delete`; nothing is deleted before the confirmation.
- The page loads the user with `GET /api/auth/me` and asks for one field: the password, or, for an account made with Microsoft (no password), the email of the account. It sends only that field to `DELETE /api/auth/me` (see [Deleting your own account](api.md#deleting-your-own-account)).
- A wrong or empty password or email shows under the field. `409 LAST_ADMIN` shows at the top with what to do: "You are the last admin, so this account cannot be deleted. Make another user an admin first." Too many attempts (`429`) also shows at the top.
- After `204` the account, its documents, files and sessions are gone, so the page forgets the session on this device and opens the home page with "Your account was deleted, with all your documents and files." The navigation and the sign-out run in one transition, like after a password change, so the message arrives and `RequireAuth` does not send the user to `/login`.

### My documents

- The page number is in the address (`/documents?page=2`), so a reload or the Back button keeps the page. A wrong value opens page 1.
- Each document is a card: the country code, the type label, the status badge, the name, the number and the two dates. The cards are in one column on a phone and two on a wider screen.
- The status comes from the API and is shown as it comes: `Valid` in green, `ExpiringSoon` as "Expiring soon" in amber, `Expired` in red. The text always says the status, so the color is never the only signal.
- The type label ("Passport" instead of `PASSPORT`) and the country name come from `GET /api/document-types`. The list does not wait for that call: while it loads, or when it fails, the card shows the codes. A screen reader reads the country name, not the code.
- The page shows a spinner while it loads, a message with "Add your first document" when there are no documents, and the error with a "Try again" button when the call fails.
- Dates without a time (`issuedAt`, `expiresAt`) are shown in UTC. Read as local time, `"2026-11-01"` would show as Oct 31 in Brazil (UTC-3).
- Delete asks inside the card ("Delete this document?") first. After it, the list loads again with "Document deleted."; when the last document of a page is deleted, the page before opens.
- When some documents need attention, a compact amber line above the cards says so ("1 expired and 2 expiring soon.") with a **Show them** link. The counts come from `GET /api/documents/summary` and load again after a delete. When that call fails, the line is not shown.
- **Search:** a box above the cards finds a text in the name, the number or the description (any case), on Enter or the **Search** button, not on every key. It goes to the address as `?q=` and to the API as `GET /api/documents?search=`. The box takes at most 100 characters, the limit of the API (`SEARCH_TOO_LONG`). A search with no result says "No documents match" with a **Clear search** button.
- **Sort by:** Oldest first (`created`), Newest first (`newest`), Name (A to Z) (`name`) or Expiry date (`expiry`, the documents without one last). It changes the list at once, as `?sort=` in the address and in the API call. "Default order" sends no `sort`, so the API uses its own: the oldest first, or the earliest expiry first in "Needs attention". A `sort` the app does not know opens the default order, so the API never answers `SORT_INVALID`.
- The search and the order are in the address with the view and the page (`/documents?q=passport&sort=name&page=2`), so a reload, the Back button and the pagination keep them. A new search or order opens page 1. The address leaves out the defaults, so it stays `/documents`.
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

### Admin area

Only the `Admin` role sees it. The API checks the role on every call (`403` for anybody else); the web app only hides the screens.

- **Access:** the header shows a **Users** link only to an admin. `RequireAdmin` (`features/admin/RequireAdmin.tsx`) wraps the admin routes inside `RequireAuth`: a signed-in user who is not an admin gets "Page not found", so the app does not tell that the page exists, and the page makes no API call.
- **The list** (`GET /api/users`): 10 per page, the oldest account first, with the page in the address (`/admin/users?page=2`) like My documents. Each user is a card with the name, the role badge, the email and the sign-up date. An address after the last page says "This page has no users" with **Go to page 1**.
- **Your own card** has no buttons, only "This is you" and a link to My account: the API does not let an admin change their own role (`CANNOT_CHANGE_OWN_ROLE`) or delete themselves (`CANNOT_DELETE_OWN_USER`), and the own name and email change on My account.
- **Make admin / Make user** calls `PATCH /api/users/{id}/role` at once, with no question, because it can be undone with the same button. The list loads again with "{name} is now an admin." (or "a user.").
- **Delete** asks inside the card first ("Delete {name}, their documents and files? This cannot be undone."), then calls `DELETE /api/users/{id}`. The list loads again with "{name} was deleted."; when the last user of a page is deleted, the page before opens.
- **Errors of an action** show above the cards with the message of the API, for example "User not found" when another admin deleted the user first, or "Cannot remove the last admin" (`LAST_ADMIN`). The next action clears them.
- **Edit** (`/admin/users/:id/edit`) loads the user with `GET /api/users/{id}` and saves the name and the email with `PUT /api/users/{id}`. The errors show under their field (`NAME_REQUIRED`, `NAME_TOO_LONG`, `EMAIL_REQUIRED`, `EMAIL_INVALID`, `EMAIL_ALREADY_IN_USE`). Save and Cancel go back to the same page of the list; Save shows "{name} was updated.". The API trims the name and lowercases the email. The role is not on this form: it changes only through its own route.

### Sign in with Microsoft

The rules and the protections live in the API (see [Security](security.md#sign-in-with-microsoft)); the web app only starts the flow and finishes it.

1. **The button** ("Sign in with Microsoft", under the form of `/login` and `/register`) is a plain link to `/api/auth/microsoft/start`, not a fetch: the whole page must follow the redirects to Microsoft and back. One button serves both pages: a new person gets an account, a known one signs in.
2. **Back from Microsoft**, the API redirects to `/sign-in/microsoft#result=<one-time code>` or `#error=<reason>`. A fragment never goes to a server, so the code does not reach logs or proxies.
3. **The page** reads the fragment once and removes it from the address bar and the history at once, so a reload or the Back button cannot show or try it again. Then:
   - `#result`: `POST /api/auth/microsoft/exchange`. `200` signs in and opens `/documents`. `409 ACCOUNT_LINK_REQUIRED` shows "An Authdoc account already uses {email}" with a password field: **Connect** calls `POST /api/auth/microsoft/link`, which connects Microsoft to that account and signs in.
   - `#error`: a message for `cancelled`, `unavailable`, `email_not_verified` or `failed`, with a link back to the sign-in page.
- **One trade per code:** a result works only once, and in development React runs every effect twice (StrictMode). A `useRef` flag lets only the first run call the API.
- **Same browser only:** the API ties the sign-in to an HttpOnly cookie that only `/api/auth/microsoft` receives. The calls of the page are same-origin, so the browser sends it on its own; the web app never reads it.
- **Set a password:** an account made with Microsoft has no password. "My account" offers "Set a password" (`POST /api/auth/password/set`), a second way in if the Microsoft account is lost, for example a work account after the person leaves the organization.

## How it talks to the API

- The API has no CORS setup, so the browser never calls it directly. In development, Vite forwards every `/api` request to `http://localhost:5297` (`frontend/vite.config.ts`). In production the API serves the built frontend itself, so both share one address (see [Development](development.md#frontend-in-production)).
- Every call goes through `apiRequest` (`frontend/src/api/client.ts`). A failure becomes an `ApiError` with the HTTP status and the API `code` (see [Error format](api.md#error-format)). The client adds two codes of its own: `NETWORK_ERROR` (the API could not be reached) and `UNKNOWN_ERROR` (an answer that is not in the API format).
- `shared/errors/errorMessages.ts` turns a code into the text for the user, and `formErrors.ts` decides which field of a form shows it. On the sign-in page, `INVALID_CREDENTIALS` always shows at the top, so the page does not tell whether the email or the password is wrong.
- The `409 ACCOUNT_LINK_REQUIRED` of Sign in with Microsoft also sends the `email` of the account; `ApiError` keeps it in `email` (`null` for every other error).

## Session

The session code is in `frontend/src/api/session.ts` (the tokens) and `frontend/src/features/auth/` (the React side).

| Part | Where it lives | Why |
|---|---|---|
| Access token (JWT) | Only in memory | It lives for 15 minutes, so losing it on a reload is fine |
| Refresh token | The `authdoc_refresh` cookie (`HttpOnly`, path `/api/auth`), set by the API | No script can read it, so an XSS bug cannot steal it. The browser sends it by itself to refresh and logout |
| Session flag | `localStorage` (`authdoc.hasSession`) | After a reload, it tells the app to try a refresh, so the user stays signed in. It is not a secret |
| Signed-in user | `AuthContext` (React Context) | Every page reads it with `useAuth()` |

- **Automatic refresh:** when a call gets `401 UNAUTHORIZED`, the app refreshes the tokens and sends the call once more. Only one refresh runs at a time, in all the tabs together, because the API accepts each refresh token only once: a Web Lock (`navigator.locks`) lets one tab refresh while the others wait, and a tab that waited sends the new cookie. Refresh and logout send no body: the token is only in the cookie, and the app never reads `refreshToken` from the JSON.
- **Session ended:** when the API rejects the refresh token (`401`), or the cookie is gone (`400 REFRESH_TOKEN_REQUIRED`), the app forgets the session and opens the sign-in page with "Your session has ended".
- **Sign out:** the app forgets the session at once and calls `POST /api/auth/logout`, which revokes the token and deletes the cookie. The call takes the same Web Lock, so it waits for a refresh on its way and sends the newest cookie. The other devices stay signed in.
- **Password change:** the API ends every session of the user, so the app signs out and asks for a new sign-in.
- **Protected pages:** `RequireAuth` sends a user without a session to the sign-in page, and back to the same page after the sign-in.
- **Older versions:** they saved the refresh token in `localStorage` (`authdoc.refreshToken`). The app deletes that key when it loads, so a browser that had only that token signs in again once.
- **Known limitation:** an XSS bug cannot steal the refresh token, but it can still call the API from the page while the page is open. A browser without Web Locks (or a page that is not https) refreshes without the lock, so two tabs that refresh together can sign one of them out. See [Security](security.md#known-limitations).

## Structure

```
frontend/
├── index.html
├── vite.config.ts      # Dev server and /api forward
└── src/
    ├── main.tsx              # Entry point, with the router and the session provider
    ├── app/                  # App.tsx (the routes) and ErrorBoundary.tsx (the error page instead of a blank screen)
    ├── styles/               # index.css: the visual identity (colors, fonts, sizes and spacing as CSS variables)
    ├── api/                  # HTTP only: client.ts (apiRequest), session.ts (tokens), types.ts (the API DTOs)
    ├── features/             # One folder per feature: its API calls, pages, components and CSS
    │   ├── auth/             # Sign in, sign up, Sign in with Microsoft, account, password, and the session in React (AuthContext, AuthProvider, RequireAuth)
    │   ├── documents/        # List, add, edit and delete documents
    │   └── admin/            # The admin area: the users list and the edit page, behind RequireAdmin
    ├── pages/                # Pages of no feature: Home, Not found, Error
    └── shared/
        ├── navigation/       # listAddress.ts: the page number and the success message of a paged list
        ├── ui/               # Shared components: Alert, Badge, Button, Card, EmptyState, Input, PageLayout, Select, Spinner, TextArea; the usePageTitle hook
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
