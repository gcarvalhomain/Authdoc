import { apiRequest } from '../../api/client.ts'
import { authRequest } from '../../api/session.ts'
import type {
  ChangePasswordRequest,
  DeleteAccountRequest,
  LoginRequest,
  LoginResponse,
  MicrosoftExchangeRequest,
  MicrosoftLinkRequest,
  RegisterUserRequest,
  SetPasswordRequest,
  UserResponse,
} from '../../api/types.ts'

// One function per call of /api/auth, so a page does not repeat the path and the method.

export function login(request: LoginRequest): Promise<LoginResponse> {
  return apiRequest<LoginResponse>('/auth/login', { method: 'POST', body: request })
}

export function register(request: RegisterUserRequest): Promise<UserResponse> {
  return apiRequest<UserResponse>('/auth/register', { method: 'POST', body: request })
}

// Ends the session on the server: the API revokes this refresh token.
export function logout(refreshToken: string): Promise<void> {
  return apiRequest<void>('/auth/logout', { method: 'POST', body: { refreshToken } })
}

// Changes the password of the signed-in user (204 No Content).
// After it, the API ends every session of the user, this one too:
// the refresh tokens are revoked and the access tokens stop working.
export function changePassword(request: ChangePasswordRequest): Promise<void> {
  return authRequest<void>('/auth/password', { method: 'PUT', body: request })
}

// Gives the first password to an account that has none (204 No Content).
// Unlike a change, it ends no session: nobody could have known a password that did not exist.
export function setPassword(request: SetPasswordRequest): Promise<void> {
  return authRequest<void>('/auth/password/set', { method: 'POST', body: request })
}

// Deletes the account of the signed-in user, with all their documents, files and
// sessions (204 No Content). Every token of the user stops working at once.
export function deleteAccount(request: DeleteAccountRequest): Promise<void> {
  return authRequest<void>('/auth/me', { method: 'DELETE', body: request })
}

// Sign in with Microsoft. The button is a plain link to /api/auth/microsoft/start (the
// browser must follow the redirects to Microsoft and back), so it has no function here.
// When Microsoft sends the person back, the API redirects to /sign-in/microsoft#result=...
// and that page trades the code for a session with one of the two calls below.
// Both work only once, and only in the browser that started the sign-in: fetch sends
// the HttpOnly cookie of /api/auth/microsoft by itself, because the call is same-origin.

// 200: the session, like a login. 409 ACCOUNT_LINK_REQUIRED: an account already uses
// the email, and linkMicrosoft must follow with its password.
export function exchangeMicrosoftResult(result: string): Promise<LoginResponse> {
  const request: MicrosoftExchangeRequest = { result }
  return apiRequest<LoginResponse>('/auth/microsoft/exchange', { method: 'POST', body: request })
}

// Connects Microsoft to the account that already uses the email, after its password
// is checked once, and signs in.
export function linkMicrosoft(result: string, password: string): Promise<LoginResponse> {
  const request: MicrosoftLinkRequest = { result, password }
  return apiRequest<LoginResponse>('/auth/microsoft/link', { method: 'POST', body: request })
}

// The signed-in user, read from the database (not from the token).
export function getMe(): Promise<UserResponse> {
  return authRequest<UserResponse>('/auth/me')
}
