// The shapes of the JSON that the API sends and receives.
// Each type has the same name as its C# DTO in Authdoc/Src/Application/DTOs.
//
// JSON has no date type, so every date arrives as text:
// - date and time (DateTime in C#): "2026-11-15T14:30:00Z"
// - date only (DateOnly in C#): "2026-11-15"

// ---------- Responses (what the API sends) ----------

export type UserRole = 'Admin' | 'User'

export type UserResponse = {
  id: string
  email: string
  name: string
  role: UserRole
  // False for an account made with Sign in with Microsoft that never set a password:
  // the account page offers "Set a password" instead of "Change password".
  hasPassword: boolean
  // True when the account can also sign in with Microsoft.
  microsoftConnected: boolean
  createdAt: string
  updatedAt: string
}

// The answer of POST /api/auth/login and POST /api/auth/refresh.
// The refresh token goes in the authdoc_refresh cookie (HttpOnly), so the web
// app does not read it from the JSON.
export type LoginResponse = {
  user: UserResponse
  token: string
  expiresAt: string
}

export type DocumentResponse = {
  id: string
  // BR, PT or ES.
  country: string
  // A code of that country, like "CPF" or "PASSPORT". The label to show comes
  // from GET /api/document-types.
  type: string
  name: string
  number: string
  description: string | null
  issuedAt: string
  expiresAt: string | null
  // Calculated by the API on every answer; the frontend shows it as it comes.
  status: DocumentStatus
  // The copy of the document (PDF, JPEG or PNG), or null when there is none.
  file: DocumentFile | null
  createdAt: string
  updatedAt: string
}

// The data of the file of a document. The file itself comes from
// GET /api/documents/{id}/file.
export type DocumentFile = {
  fileName: string
  // application/pdf, image/jpeg or image/png, from the first bytes of the file.
  contentType: string
  sizeBytes: number
  uploadedAt: string
}

// Like an enum in C#, but TypeScript uses the texts themselves:
// - Valid: no expiry date, or more than 30 days left;
// - ExpiringSoon: expires today or within the next 30 days;
// - Expired: the expiry date is before today.
export type DocumentStatus = 'Valid' | 'ExpiringSoon' | 'Expired'

// The answer of GET /api/documents/summary: how many of the user's documents
// are in each status, and the ones that need attention first.
export type DocumentSummaryResponse = {
  // valid + expiringSoon + expired = total.
  total: number
  valid: number
  expiringSoon: number
  expired: number
  // At most 5 expired or expiring soon documents, the earliest expiry date first.
  needsAttention: DocumentAttentionResponse[]
}

// A short view of a document for the notice: no number, no description and no file.
export type DocumentAttentionResponse = {
  id: string
  country: string
  type: string
  name: string
  // Always present: only documents with an expiry date need attention.
  expiresAt: string
  status: DocumentStatus
  // expiresAt minus today, in days: 0 expires today, a negative number is the
  // days since it expired. The API counts it, so the frontend never does.
  daysLeft: number
}

// One page of a list. T is the type of each item,
// for example PagedResponse<DocumentResponse>.
export type PagedResponse<T> = {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

// The body of every error answer.
export type ErrorResponse = {
  code: string
  message: string
}

// The 409 ACCOUNT_LINK_REQUIRED of Sign in with Microsoft: the usual error body plus
// the email of the account that already exists, so the page can say which one it is.
export type AccountLinkRequiredResponse = ErrorResponse & {
  email: string
}

// ---------- Requests (what the frontend sends) ----------

export type LoginRequest = {
  email: string
  password: string
}

export type RegisterUserRequest = {
  name: string
  email: string
  password: string
  confirmationPassword: string
}

export type ChangePasswordRequest = {
  currentPassword: string
  newPassword: string
  confirmationPassword: string
}

// The first password of an account that has none (made with Sign in with Microsoft).
export type SetPasswordRequest = {
  newPassword: string
  confirmationPassword: string
}

// The proof that the account is yours, for DELETE /api/auth/me. An account with a
// password sends the password; an account without one (made with Microsoft) sends
// its own email. The other field is left out.
export type DeleteAccountRequest = {
  password?: string
  email?: string
}

// result: the one-time code that the API put in the address of /sign-in/microsoft.
export type MicrosoftExchangeRequest = {
  result: string
}

// The same code, plus the password of the Authdoc account that already uses the email.
export type MicrosoftLinkRequest = {
  result: string
  password: string
}

// What an admin changes with PUT /api/users/{id}. The role is not here:
// only PATCH /api/users/{id}/role changes it.
export type UpdateUserRequest = {
  name: string
  email: string
}

// The body of PATCH /api/users/{id}/role.
export type UpdateUserRoleRequest = {
  role: UserRole
}

// Create and update of a document send the same fields, so one type is enough.
export type DocumentRequest = {
  country: string
  type: string
  name: string
  number: string
  description: string | null
  // Optional only so that an empty date can be left out. Without it, the API
  // answers ISSUED_AT_REQUIRED; with an empty text ("") it answers INVALID_REQUEST.
  issuedAt?: string
  expiresAt: string | null
}

// The answer of GET /api/document-types: the countries and the document types of each one.
export type DocumentTypesResponse = {
  countries: CountryOption[]
}

export type CountryOption = {
  code: string
  name: string
  // In the order the form shows them, with OTHER last.
  types: DocumentTypeOption[]
}

export type DocumentTypeOption = {
  code: string
  label: string
  // A regular expression for the number, or null for OTHER (any text).
  // It uses only syntax that .NET and JavaScript read the same way.
  pattern: string | null
  // Help for the user, like "11 digits".
  format: string
  example: string | null
}
