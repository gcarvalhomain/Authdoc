import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { LoginResponse } from './types.ts'

// session.ts keeps its state in module variables and cleans localStorage when it
// loads, so every test imports a new copy of it, after the fakes below are in place.
type Session = typeof import('./session.ts')

const sessionFlagKey = 'authdoc.hasSession'
const oldRefreshTokenKey = 'authdoc.refreshToken'

// A Map with the methods of localStorage that session.ts uses.
class FakeStorage {
  private items = new Map<string, string>()
  getItem(key: string): string | null {
    return this.items.get(key) ?? null
  }
  setItem(key: string, value: string): void {
    this.items.set(key, value)
  }
  removeItem(key: string): void {
    this.items.delete(key)
  }
}

// The JSON of a refresh after Task 86 of the API: no refreshToken in it.
function loginJson(token: string): LoginResponse {
  return {
    user: {
      id: 'user-1',
      name: 'Ana',
      email: 'ana@example.com',
      role: 'User',
      hasPassword: true,
      hasMicrosoft: false,
      createdAt: '2026-01-01T00:00:00Z',
      updatedAt: '2026-01-01T00:00:00Z',
    },
    token,
    expiresAt: '2026-01-01T00:15:00Z',
  } as unknown as LoginResponse
}

function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

let storage: FakeStorage
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>

async function loadSession(): Promise<Session> {
  vi.resetModules()
  return import('./session.ts')
}

beforeEach(() => {
  storage = new FakeStorage()
  fetchMock = vi.fn<typeof fetch>()
  vi.stubGlobal('localStorage', storage)
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('session flag', () => {
  it('saves only a flag on sign-in, never a token', async () => {
    const session = await loadSession()

    session.startSession(loginJson('access-1'))

    expect(storage.getItem(sessionFlagKey)).toBe('true')
    expect(storage.getItem(oldRefreshTokenKey)).toBeNull()
    expect(session.hasSession()).toBe(true)
    expect(session.getAccessToken()).toBe('access-1')
  })

  it('forgets the flag and the access token on clearSession', async () => {
    const session = await loadSession()
    session.startSession(loginJson('access-1'))

    session.clearSession()

    expect(storage.getItem(sessionFlagKey)).toBeNull()
    expect(session.hasSession()).toBe(false)
    expect(session.getAccessToken()).toBeNull()
  })

  it('deletes the refresh token that older versions saved', async () => {
    storage.setItem(oldRefreshTokenKey, 'old-refresh-token')

    const session = await loadSession()

    expect(storage.getItem(oldRefreshTokenKey)).toBeNull()
    expect(session.hasSession()).toBe(false)
  })
})

describe('refreshSession', () => {
  it('sends no body, because the refresh token goes in the cookie', async () => {
    storage.setItem(sessionFlagKey, 'true')
    fetchMock.mockResolvedValue(jsonResponse(200, loginJson('access-2')))
    const session = await loadSession()

    const response = await session.refreshSession()

    expect(response.token).toBe('access-2')
    expect(session.getAccessToken()).toBe('access-2')
    expect(fetchMock).toHaveBeenCalledOnce()
    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/auth/refresh')
    expect(init?.method).toBe('POST')
    expect(init?.body).toBeUndefined()
  })

  it('does not call the API when there is no session', async () => {
    const session = await loadSession()

    await expect(session.refreshSession()).rejects.toMatchObject({ status: 401 })
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('sends one call when two refreshes start together', async () => {
    storage.setItem(sessionFlagKey, 'true')
    fetchMock.mockResolvedValue(jsonResponse(200, loginJson('access-2')))
    const session = await loadSession()

    await Promise.all([session.refreshSession(), session.refreshSession()])

    expect(fetchMock).toHaveBeenCalledOnce()
  })

  it.each([
    ['401 INVALID_REFRESH_TOKEN', 401, 'INVALID_REFRESH_TOKEN'],
    ['400 REFRESH_TOKEN_REQUIRED (the cookie is gone)', 400, 'REFRESH_TOKEN_REQUIRED'],
  ])('ends the session on %s', async (_name, status, code) => {
    storage.setItem(sessionFlagKey, 'true')
    fetchMock.mockResolvedValue(jsonResponse(status, { code, message: 'No' }))
    const session = await loadSession()
    const expired = vi.fn()
    session.onSessionExpired(expired)

    await expect(session.refreshSession()).rejects.toMatchObject({ status, code })

    expect(session.hasSession()).toBe(false)
    expect(expired).toHaveBeenCalledOnce()
  })

  it('keeps the session when the network fails', async () => {
    storage.setItem(sessionFlagKey, 'true')
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'))
    const session = await loadSession()
    const expired = vi.fn()
    session.onSessionExpired(expired)

    await expect(session.refreshSession()).rejects.toMatchObject({ code: 'NETWORK_ERROR' })

    expect(session.hasSession()).toBe(true)
    expect(expired).not.toHaveBeenCalled()
  })
})

describe('endSession', () => {
  it('forgets the session at once and calls logout with no body', async () => {
    fetchMock.mockResolvedValue(new Response(null, { status: 204 }))
    const session = await loadSession()
    session.startSession(loginJson('access-1'))

    const done = session.endSession()

    expect(session.hasSession()).toBe(false)
    expect(session.getAccessToken()).toBeNull()
    await done
    expect(fetchMock).toHaveBeenCalledOnce()
    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/auth/logout')
    expect(init?.method).toBe('POST')
    expect(init?.body).toBeUndefined()
  })

  it('does not call logout when there is no session', async () => {
    const session = await loadSession()

    await session.endSession()

    expect(fetchMock).not.toHaveBeenCalled()
  })

  // A refresh on its way rotates the cookie. Logout waits for it, so it sends the
  // new cookie and the API revokes the token that is really in the browser.
  it('waits for a refresh on its way before it calls logout', async () => {
    storage.setItem(sessionFlagKey, 'true')
    let answerRefresh!: (response: Response) => void
    fetchMock
      .mockReturnValueOnce(new Promise((resolve) => (answerRefresh = resolve)))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
    const session = await loadSession()

    const refresh = session.refreshSession().catch((error: unknown) => error)
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalledOnce())
    const logout = session.endSession()
    await new Promise((resolve) => setTimeout(resolve, 10))
    expect(fetchMock).toHaveBeenCalledOnce()

    answerRefresh(jsonResponse(200, loginJson('access-2')))
    await logout

    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(fetchMock.mock.calls[1][0]).toBe('/api/auth/logout')
    // The refresh answer arrived after the sign-out, so its token is not kept.
    expect(await refresh).toMatchObject({ status: 401 })
    expect(session.getAccessToken()).toBeNull()
    expect(session.hasSession()).toBe(false)
  })
})
