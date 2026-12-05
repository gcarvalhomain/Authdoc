import { startTransition, useEffect, useState, type SubmitEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../../api/client.ts'
import type { UserResponse } from '../../api/types.ts'
import { deleteAccount, getMe } from './api.ts'
import { getErrorMessage } from '../../shared/errors/errorMessages.ts'
import {
  emptyFormErrors,
  toFormErrors,
  type FieldByCode,
  type FormErrors,
} from '../../shared/errors/formErrors.ts'
import { useAuth } from './AuthContext.ts'
import Alert from '../../shared/ui/Alert.tsx'
import Button from '../../shared/ui/Button.tsx'
import Card from '../../shared/ui/Card.tsx'
import Input from '../../shared/ui/Input.tsx'
import PageLayout from '../../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../../shared/ui/usePageTitle.ts'
import Spinner from '../../shared/ui/Spinner.tsx'
import './AuthPage.css'

// The page asks for one field: the password, or the email for an account without one.
type ConfirmationField = 'password' | 'email'

// The validation codes of DELETE /api/auth/me (see "Deleting your own account" in
// docs/api.md). Any other code (too many attempts, no connection...) shows at the top.
const fieldByCode: FieldByCode<ConfirmationField> = {
  CURRENT_PASSWORD_REQUIRED: 'password',
  CURRENT_PASSWORD_INCORRECT: 'password',
  CONFIRMATION_EMAIL_INCORRECT: 'email',
}

// The API text "Cannot remove the last admin" is written for the admin area.
// On this page the user needs to know what to do instead.
const lastAdminMessage =
  'You are the last admin, so this account cannot be deleted. Make another user an admin first.'

// What this page sends to the Home page after a success.
export type AccountDeletedState = { accountDeleted: true }

function DeleteAccountPage() {
  usePageTitle('Delete account')
  const navigate = useNavigate()
  const { signOut } = useAuth()
  const [user, setUser] = useState<UserResponse | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [confirmation, setConfirmation] = useState('')
  const [errors, setErrors] = useState<FormErrors<ConfirmationField>>(emptyFormErrors)
  const [isSubmitting, setIsSubmitting] = useState(false)

  // The page asks the API for the user, like the account page: an account made with
  // Microsoft may have set a password after the sign-in, and the session does not know.
  useEffect(() => {
    let ignore = false
    getMe()
      .then((me) => {
        if (!ignore) {
          setUser(me)
        }
      })
      .catch((caught: unknown) => {
        if (!ignore) {
          setLoadError(getErrorMessage(caught))
        }
      })

    return () => {
      ignore = true
    }
  }, [])

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    if (user === null) {
      return
    }

    setErrors(emptyFormErrors())
    setIsSubmitting(true)

    try {
      // Only the field of this kind of account is sent, as the API expects.
      await deleteAccount(user.hasPassword ? { password: confirmation } : { email: confirmation })
    } catch (caught) {
      setErrors(
        caught instanceof ApiError && caught.code === 'LAST_ADMIN'
          ? { fields: {}, form: lastAdminMessage }
          : toFormErrors(caught, fieldByCode),
      )
      setIsSubmitting(false)
      return
    }

    // The account and every session are gone, so the tokens on this device do not
    // work anymore. The app forgets them and goes to the Home page. Like the change
    // password page, signOut goes in the same transition as the navigation, so the
    // Home page gets the message and RequireAuth does not send the user to /login.
    const state: AccountDeletedState = { accountDeleted: true }
    startTransition(() => {
      navigate('/', { replace: true, state })
      signOut()
    })
  }

  return (
    <PageLayout>
      <Card className="auth-card">
        <h1>Delete account</h1>
        <p className="auth-subtitle">
          This deletes your account, all your documents and their files, and signs you out on
          all your devices. It cannot be undone.
        </p>

        {loadError && <Alert variant="error">{loadError}</Alert>}
        {!loadError && !user && <Spinner />}
        {errors.form && <Alert variant="error">{errors.form}</Alert>}

        {user && (
          <form className="auth-form" onSubmit={handleSubmit} noValidate>
            {user.hasPassword ? (
              <Input
                label="Password"
                name="password"
                type="password"
                autoComplete="current-password"
                value={confirmation}
                onChange={setConfirmation}
                error={errors.fields.password}
                disabled={isSubmitting}
              />
            ) : (
              // An account made with Microsoft has no password, so the user types
              // the email of the account to show that the deletion is on purpose.
              <Input
                label={`Type ${user.email} to confirm`}
                name="email"
                type="email"
                autoComplete="off"
                value={confirmation}
                onChange={setConfirmation}
                error={errors.fields.email}
                disabled={isSubmitting}
              />
            )}
            <Button type="submit" variant="danger" disabled={isSubmitting}>
              {isSubmitting ? 'Deleting account...' : 'Delete my account'}
            </Button>
          </form>
        )}

        <p className="auth-footer">
          <Link to="/account">Back to my account</Link>
        </p>
      </Card>
    </PageLayout>
  )
}

export default DeleteAccountPage
