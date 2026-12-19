# Authdoc

**A user management API where each user owns and manages their own documents.**

Authdoc is an **ASP.NET Core 10** Minimal API with **JWT** authentication, roles and sessions, plus a **React + TypeScript** web app. Each user signs up, signs in and keeps a private list of their documents (type, number, issue date and expiry date). Admins manage the accounts, but they cannot see anyone's documents.

> **Each user accesses only their own documents.** This is the main rule of the project, and it has no exception.

It is a portfolio project, built to practice a complete and secure backend, a frontend that uses it, and a DevOps workflow on Azure DevOps.

**Live demo:** https://authdoc-gabriel-e8aya9gvcgfkc2gf.francecentral-01.azurewebsites.net. The first load can take up to a minute, because the free database pauses when idle.

## Features

**Users and access**

- Public sign-up, sign-in and sign-out, with JWT access tokens and refresh tokens (rotation and revocation)
- Sign in with Microsoft (personal, work or school accounts). It connects to an existing account only after its password is confirmed once, and an account made with Microsoft can set a password as a second way in
- Password change that ends every session of the user at once
- Delete your own account, with every document, file and session, after confirming the password
- Two roles: `User` and `Admin`. Admins list, edit, delete and promote users, and the last admin is always protected
- Rate limiting on sign-up, sign-in, password change, refresh and logout

**Documents**

- Add, list (with pagination, search and sort), read, edit and delete your own documents
- Another user's document always answers `404`, so the API never reveals that it exists
- An expiry summary (how many documents are valid, expiring soon or expired) and a status filter on the list

**Web app**

- Sign-in (email and password, or Microsoft), sign-up, my account, change or set a password, delete my account, and the pages to list (with search and sort), add, edit and delete documents
- An admin area to list, edit, promote and delete users, shown only to admins
- The session survives a page reload and refreshes its token on its own
- Expiry notices in the app: a "Needs attention" card on the Home page, and a line on the list that opens only the expired and expiring soon documents

## Stack

| Layer | Technology |
|---|---|
| API | .NET 10, ASP.NET Core Minimal APIs |
| Data | Entity Framework Core 10 + SQL Server (code-first migrations) |
| Security | JWT Bearer, PBKDF2 password hashing (ASP.NET Core Identity) |
| Docs | OpenAPI + [Scalar](https://scalar.com) |
| Tests | xUnit, `WebApplicationFactory`, EF Core InMemory; Vitest for the frontend |
| Frontend | React 19, TypeScript, Vite, React Router |
| CI/CD | Azure Pipelines, Azure App Service |

## Architecture

```
├── Authdoc/                 # The API
│   ├── Program.cs           # Composition: DI, JWT, policies, rate limiting, startup
│   └── Src/
│       ├── Endpoints/       # HTTP routes and input validation
│       ├── Application/     # DTOs and services (business rules)
│       ├── Data/            # DbContext, migrations, first admin seed
│       ├── Models/Entities/ # User, Document, RefreshToken
│       ├── Responses/       # Error format and global exception handling
│       └── Validators/      # Email validation
├── Authdoc.Tests/           # Unit and integration tests
├── frontend/                # The web app (details in docs/frontend.md)
│   └── src/
│       ├── app/             # Routes
│       ├── api/             # HTTP client, session tokens, API types
│       ├── features/        # One folder per feature: auth, documents
│       ├── pages/           # Home and Not found
│       ├── shared/          # Shared UI components and error messages
│       └── styles/          # Visual identity (CSS variables)
└── docs/                    # Detailed documentation
```

Each request goes through three layers: **endpoint** (HTTP only) → **service** (business rules) → **DbContext** (database).

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API (JWT middleware)
    participant E as Endpoint
    participant S as Service
    participant D as SQL Server

    C->>A: Authorization: Bearer <token>
    A->>A: Checks signature, issuer, audience and lifetime
    A->>D: Same user, same role, same security stamp?
    D-->>A: Yes (otherwise 401)
    A->>E: User of the token + role policy
    E->>S: Validated request
    S->>D: Query filtered by the owner
    D-->>S: Data
    S-->>E: Response DTO
    E-->>C: 200 / 201 / 204 / 4xx
```

## Getting started

You need the .NET 10 SDK, SQL Server and Node.js 20.19 or newer.

```bash
# 1. Secrets (once): a JWT key of 32+ bytes and the first admin password
cd Authdoc
dotnet user-secrets set "Jwt:Key" "<a-random-key-of-at-least-32-bytes>"
dotnet user-secrets set "SeedData:AdminPassword" "<a-strong-password>"
cd ..

# 2. API: applies the migrations and creates the first admin on startup
dotnet run --project Authdoc        # http://localhost:5297 (Scalar docs at /scalar)

# 3. Web app, in another terminal
cd frontend
npm install
npm run dev                         # http://localhost:5173

# 4. Tests
dotnet test
```

The first admin is `admin@system.com`, with the password from step 1. [Development](docs/development.md) explains how to generate the key, all the settings, the first admin and the CI/CD pipeline.

## API overview

| Area | Routes | Access |
|---|---|---|
| Auth | `POST /api/auth/register`, `login`, `refresh`, `logout`; `GET`, `DELETE /api/auth/me`; `PUT /api/auth/password`; `POST /api/auth/password/set` | Public, except `me` and the two `password` routes |
| Sign in with Microsoft | `GET /api/auth/microsoft/start`, `callback`; `POST /api/auth/microsoft/exchange`, `link` | Public (the browser that started the sign-in) |
| Users | `GET`, `PUT`, `DELETE /api/users/{id}`, `GET /api/users`, `PATCH /api/users/{id}/role` | Admin |
| Documents | `POST`, `GET /api/documents`, `GET /api/documents/summary`, `GET`, `PUT`, `DELETE /api/documents/{id}` | Signed-in user, own documents only |

Every error has the same shape, with a stable code for the client:

```json
{ "code": "EMAIL_INVALID", "message": "Email is invalid" }
```

The full list of routes, rules and error codes is in the [API reference](docs/api.md).

## Security highlights

- Every request checks in the database that the user of the token still exists, with the same role and the same **security stamp**. So a deleted user, a changed role or a changed password blocks old tokens at once.
- The refresh token travels only in an `HttpOnly`, `SameSite=Strict` cookie, never in the JSON, so JavaScript (and an XSS bug) cannot read it.
- Refresh tokens are stored only as hashes and work only once, even with two requests at the same time. A used token that comes back ends every session of the user, because it means someone has a copy.
- Sign in with Microsoft runs on the server (authorization code with PKCE and a client secret) and checks the signature, issuer, audience and nonce of the ID token. The account is tied to the Microsoft tenant and object id, never to the email alone, and an email that Microsoft did not verify never opens an existing account.
- Every document query filters by the user id from the token, never from the request.
- Every response has security headers (`nosniff`, `no-referrer`, no framing, HSTS), and access tokens live 15 minutes.
- Secrets live in User Secrets or environment variables, never in the repository.

The details and the known limitations are in [Security](docs/security.md).

## Roadmap

- [x] Users, roles, sessions and rate limiting
- [x] Documents with owner-only access
- [x] Web app version 1 (account, password and documents)
- [x] Validity status of each document: `Valid`, `ExpiringSoon` (30 days or less) or `Expired`
- [x] File upload (PDF, JPG, PNG, up to 10 MB)
- [x] Refresh token reuse detection
- [x] Rate limiting per client IP behind the Azure proxy
- [x] Production deploy on Azure (API and web app, one address)
- [x] Sign in with Microsoft
- [x] Expiry notifications in the app
- [x] Delete your own account
- [x] Search and sort in the documents list
- [x] Refresh token only in an HttpOnly cookie
- [x] Admin area in the web app

## How I use AI in this project

I use AI agents during development, with fixed rules: branches, code and commits follow a standard I defined, I review every change before the merge, and I study the concepts behind each change, so I can explain every decision in this repository.

## Documentation

| Document | What is inside |
|---|---|
| [API reference](docs/api.md) | Routes, a first complete flow, business rules and error codes |
| [Development](docs/development.md) | Settings, secrets, first admin, database, tests and CI/CD |
| [Frontend](docs/frontend.md) | Pages, the API client, the session and the folder structure |
| [Security](docs/security.md) | How users and documents are protected, and the known limitations |
