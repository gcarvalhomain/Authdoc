import { useEffect, useState } from 'react'
import { Link, useLocation } from 'react-router'
import { getMe } from './api.ts'
import { getErrorMessage } from '../../shared/errors/errorMessages.ts'
import type { UserResponse } from '../../api/types.ts'
import Alert from '../../shared/ui/Alert.tsx'
import PageLayout from '../../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../../shared/ui/usePageTitle.ts'
import Spinner from '../../shared/ui/Spinner.tsx'
import type { PasswordSetState } from './SetPasswordPage.tsx'
import '../../shared/ui/Button.css'
import './AccountPage.css'

function formatDate(isoDate: string): string {
  return new Date(isoDate).toLocaleDateString('en-US', { dateStyle: 'long' })
}

// True only for the exact value that the set password page sends.
function readPasswordSet(state: unknown): boolean {
  return (
    typeof state === 'object' &&
    state !== null &&
    (state as Partial<PasswordSetState>).passwordSet === true
  )
}

function AccountPage() {
  usePageTitle('My account')
  const location = useLocation()
  const passwordSet = readPasswordSet(location.state)
  const [user, setUser] = useState<UserResponse | null>(null)
  const [error, setError] = useState<string | null>(null)

  // useEffect runs after the page is drawn. With [] it runs once, when the page opens.
  // The page asks the API for the user (and does not use the one in the session),
  // because an admin can change the name or the email after the sign-in.
  useEffect(() => {
    // If the user leaves the page before the answer arrives, ignore it.
    let ignore = false
    getMe()
      .then((me) => {
        if (!ignore) {
          setUser(me)
        }
      })
      .catch((caught: unknown) => {
        if (!ignore) {
          setError(getErrorMessage(caught))
        }
      })

    return () => {
      ignore = true
    }
  }, [])

  return (
    <PageLayout>
      <h1>My account</h1>

      {error && <Alert variant="error">{error}</Alert>}
      {!error && passwordSet && (
        <Alert variant="success">
          Your password was set. You can now sign in with your email and password too.
        </Alert>
      )}
      {!error && !user && <Spinner />}

      {user && (
        <dl className="account-details">
          <dt>Name</dt>
          <dd>{user.name}</dd>
          <dt>Email</dt>
          <dd>{user.email}</dd>
          <dt>Role</dt>
          <dd>{user.role}</dd>
          <dt>Member since</dt>
          <dd>{formatDate(user.createdAt)}</dd>
          {user.microsoftConnected && (
            <>
              <dt>Microsoft</dt>
              <dd>Connected</dd>
            </>
          )}
        </dl>
      )}

      {user && (
        <p className="account-actions">
          {/* A link with the button classes: it opens a page, so it is a link.
              An account made with Microsoft has no password yet, so it sets one
              (a way in if the Microsoft account is lost) instead of changing it. */}
          {user.hasPassword ? (
            <Link className="button button-secondary" to="/account/password">
              Change password
            </Link>
          ) : (
            <Link className="button button-secondary" to="/account/password/set">
              Set a password
            </Link>
          )}
        </p>
      )}

      {/* Kept apart and in red, so nobody takes it for a normal action. The link only
          opens the delete page, which asks for the password or the email first. */}
      {user && (
        <section className="account-danger" aria-labelledby="delete-account-heading">
          <h2 id="delete-account-heading">Delete account</h2>
          <p>
            Deletes your account, all your documents and their files. It cannot be undone.
          </p>
          <Link className="button button-danger" to="/account/delete">
            Delete account
          </Link>
        </section>
      )}
    </PageLayout>
  )
}

export default AccountPage
