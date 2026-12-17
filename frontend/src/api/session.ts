import { apiRequest, ApiError, type RequestOptions } from './client.ts'
import type { LoginResponse } from './types.ts'

// Where the session of the signed-in user lives.
//
// - The access token (JWT) stays only in memory, in the variable below. It is
//   lost when the page reloads, and that is fine: it lives for 15 minutes only.
// - The refresh token lives in the `authdoc_refresh` cookie, which the API sets
//   on sign-in and on every refresh. The cookie is HttpOnly, so no script on the
//   page can read it, not even this code: the browser sends it by itself to
//   /api/auth (fetch sends same-origin cookies by default).
// - localStorage keeps only a flag that says "this browser has a session". After
//   a reload, the flag tells the app to try a refresh (POST /api/auth/refresh),
//   so the user stays signed in. Without the flag, the app does not call the API.
//
// See "Session" in docs/frontend.md.

const sessionFlagKey = 'authdoc.hasSession'
// Older versions saved the refresh token itself here. It is deleted once, when
// this module loads. A browser that had only that token signs in again once.
const oldRefreshTokenKey = 'authdoc.refreshToken'

let accessToken: string | null = null
let refreshing: Promise<LoginResponse> | null = null
// Changes on every clearSession. A refresh that started before a sign-out sees
// another number when its answer arrives, so it does not save the tokens again.
let sessionNumber = 0
const expiredListeners = new Set<() => void>()

removeOldRefreshToken()

// Saves the session of a sign-in or a refresh. The refresh token is already in
// the cookie: the JSON of the answer is not read for it.
export function startSession(login: LoginResponse): void {
  accessToken = login.token
  writeSessionFlag(true)
}

// Forgets the session on this device. The cookie stays until the API deletes it
// (endSession calls logout for that).
export function clearSession(): void {
  sessionNumber++
  accessToken = null
  writeSessionFlag(false)
}

export function getAccessToken(): string | null {
  return accessToken
}

// True when this browser has a session to restore with a refresh.
export function hasSession(): boolean {
  try {
    return localStorage.getItem(sessionFlagKey) === 'true'
  } catch {
    // The browser can block localStorage (for example, some private windows).
    return false
  }
}

// Exchanges the refresh token in the cookie for a new access token and a new cookie.
//
// Only one refresh runs at a time. The API accepts each refresh token only once,
// so two refresh calls with the same cookie would end the session: the second
// call gets 401. When a refresh is already on its way, the caller gets the same
// promise and waits for that answer.
export function refreshSession(): Promise<LoginResponse> {
  refreshing ??= withSessionLock(refreshWithCookie).finally(() => {
    refreshing = null
  })
  return refreshing
}

// Signs out: forgets the session on this device at once, then asks the API to
// revoke the refresh token and delete the cookie (POST /api/auth/logout).
//
// The call waits for a refresh that is on its way, because that refresh changes
// the cookie: logout then sends the new cookie, and no valid token stays in the
// browser. If the call fails (no network), the token stops working on its own
// when it expires.
export function endSession(): Promise<void> {
  const signedIn = hasSession() || accessToken !== null
  clearSession()
  if (!signedIn) {
    return Promise.resolve()
  }

  return withSessionLock(() => apiRequest<void>('/auth/logout', { method: 'POST' }))
}

// Calls a route that needs a signed-in user: like apiRequest, plus the
// Authorization header with the access token.
//
// When the API answers 401 UNAUTHORIZED (the access token expired, or the role
// of the user changed), it refreshes the tokens and sends the call once more.
// Sending a POST again is safe here: the API checks the token before it runs
// the endpoint, so the first call did not change anything.
export async function authRequest<T>(
  path: string,
  options: Omit<RequestOptions, 'token'> = {},
): Promise<T> {
  // After a reload, the access token exists only after the first refresh.
  const sentToken = accessToken ?? (await refreshSession()).token

  try {
    return await apiRequest<T>(path, { ...options, token: sentToken })
  } catch (error) {
    if (!(error instanceof ApiError) || error.code !== 'UNAUTHORIZED') {
      throw error
    }

    // While this call was on its way, another call may have refreshed the tokens
    // already. Then the new access token is enough, and no new refresh is needed.
    const newToken =
      accessToken !== null && accessToken !== sentToken
        ? accessToken
        : (await refreshSession()).token

    // Only one more try: if the new token fails too, the error goes to the page.
    return apiRequest<T>(path, { ...options, token: newToken })
  }
}

// Calls the listener when the API rejects the refresh token, so the app knows
// that the session is over. Returns a function that removes the listener.
export function onSessionExpired(listener: () => void): () => void {
  expiredListeners.add(listener)
  return () => {
    expiredListeners.delete(listener)
  }
}

// The name of the lock that every tab of the app shares.
const sessionLockName = 'authdoc.refresh'

// Runs refresh and logout one at a time, in all the tabs together. All the tabs
// share the cookie, and the API accepts each refresh token only once: if two tabs
// sent the same cookie, the API would see a used token come back.
//
// navigator.locks (the Web Locks API) gives the lock to one tab at a time, and
// the other tabs wait. The browser reads the cookie when the call leaves, so a
// tab that waited sends the new cookie that the first refresh got, not the used one.
async function withSessionLock<T>(task: () => Promise<T>): Promise<T> {
  // Old browsers, and pages that are not https (except localhost), have no Web Locks.
  if (!('locks' in navigator)) {
    return task()
  }

  return navigator.locks.request(sessionLockName, task)
}

async function refreshWithCookie(): Promise<LoginResponse> {
  if (!hasSession()) {
    throw new ApiError(401, 'UNAUTHORIZED', 'There is no session to refresh')
  }

  const startedIn = sessionNumber
  let response: LoginResponse
  try {
    // No body: the refresh token goes in the cookie.
    response = await apiRequest<LoginResponse>('/auth/refresh', { method: 'POST' })
  } catch (error) {
    // After a sign-out there is no session to end, so nothing happens.
    if (isSessionOver(error) && startedIn === sessionNumber) {
      clearSession()
      expiredListeners.forEach((listener) => listener())
    }
    throw error
  }

  // The user signed out while this refresh was on its way: the new tokens are not saved.
  if (startedIn !== sessionNumber) {
    throw new ApiError(401, 'UNAUTHORIZED', 'The session ended during the refresh')
  }

  startSession(response)
  return response
}

// 401: the refresh token is expired, revoked or already used.
// 400 REFRESH_TOKEN_REQUIRED: the browser has no cookie anymore (it expired, or
// the user deleted it). Both mean that the session is over.
// Other errors (no network, 429) do not end the session: the next try can work.
function isSessionOver(error: unknown): boolean {
  return (
    error instanceof ApiError &&
    (error.status === 401 || (error.status === 400 && error.code === 'REFRESH_TOKEN_REQUIRED'))
  )
}

function writeSessionFlag(signedIn: boolean): void {
  try {
    if (signedIn) {
      localStorage.setItem(sessionFlagKey, 'true')
    } else {
      localStorage.removeItem(sessionFlagKey)
    }
  } catch {
    // Without localStorage the session still works, but a reload signs the user out.
  }
}

function removeOldRefreshToken(): void {
  try {
    localStorage.removeItem(oldRefreshTokenKey)
  } catch {
    // Without localStorage there is nothing to delete.
  }
}
