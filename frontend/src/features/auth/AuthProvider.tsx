import { useEffect, useState, type ReactNode } from 'react'
import {
  endSession,
  hasSession,
  onSessionExpired,
  refreshSession,
  startSession,
} from '../../api/session.ts'
import type { LoginResponse } from '../../api/types.ts'
import { AuthContext, type AuthState } from './AuthContext.ts'

type AuthProviderProps = {
  children: ReactNode
}

// Keeps the session of the app and gives it to every component through AuthContext.
function AuthProvider({ children }: AuthProviderProps) {
  // When this browser has a session, the app starts as 'loading' and tries to
  // restore it. Without one, there is nothing to restore.
  const [auth, setAuth] = useState<AuthState>(() =>
    hasSession() ? { status: 'loading' } : { status: 'signedOut', sessionExpired: false },
  )

  // Runs once, when the app opens: exchanges the refresh token cookie for new tokens.
  useEffect(() => {
    if (!hasSession()) {
      return
    }

    // In development, StrictMode runs this effect twice on purpose. The first run
    // is cancelled (ignore = true), and refreshSession makes both runs share one call.
    let ignore = false
    refreshSession()
      .then((response) => {
        if (!ignore) {
          setAuth({ status: 'signedIn', user: response.user })
        }
      })
      .catch(() => {
        // If the API rejected the token, the listener below has already set
        // { sessionExpired: true }. "current" keeps that state and does not overwrite it.
        if (!ignore) {
          setAuth((current) =>
            current.status === 'loading' ? { status: 'signedOut', sessionExpired: false } : current,
          )
        }
      })

    return () => {
      ignore = true
    }
  }, [])

  // When the API rejects the refresh token, the user is signed out. On a page
  // inside RequireAuth, this sends the user to the sign-in page at once.
  useEffect(
    () => onSessionExpired(() => setAuth({ status: 'signedOut', sessionExpired: true })),
    [],
  )

  function signIn(login: LoginResponse) {
    startSession(login)
    setAuth({ status: 'signedIn', user: login.user })
  }

  function signOut() {
    // The user is signed out on this device at once, without waiting for the API.
    // The logout call revokes the refresh token and deletes the cookie. If it fails
    // (no network), the token stops working on its own when it expires.
    endSession().catch(() => {})
    setAuth({ status: 'signedOut', sessionExpired: false })
  }

  // React 19: a Context works as its own provider component.
  return <AuthContext value={{ auth, signIn, signOut }}>{children}</AuthContext>
}

export default AuthProvider
