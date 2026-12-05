import { useState, type SubmitEvent } from 'react'
import { Link, Navigate, useLocation, useNavigate } from 'react-router'
import { login } from './api.ts'
import { sessionEnded } from '../../shared/errors/errorMessages.ts'
import {
  emptyFormErrors,
  hasFormErrors,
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
import MicrosoftSignInButton from './MicrosoftSignInButton.tsx'
import type { PasswordChangedState } from './ChangePasswordPage.tsx'
import './AuthPage.css'

type LoginField = 'email' | 'password'

// A wrong email or password is INVALID_CREDENTIALS, which is not in this map, so it
// shows at the top of the form: the page must not tell which of the two is wrong.
const fieldByCode: FieldByCode<LoginField> = {
  EMAIL_REQUIRED: 'email',
  PASSWORD_REQUIRED: 'password',
}

// Three pages send state to this page:
// - the sign-up page sends { registeredEmail } after it creates an account;
// - RequireAuth sends { from } with the page the user tried to open;
// - the change password page sends { passwordChanged: true } (see readPasswordChanged).
// The state can be anything (or nothing), so each part is checked before it is used.
function readText(state: unknown, key: 'registeredEmail' | 'from'): string | null {
  if (typeof state === 'object' && state !== null && key in state) {
    const value: unknown = (state as Record<string, unknown>)[key]
    return typeof value === 'string' ? value : null
  }

  return null
}

// True only for the exact value that the change password page sends.
function readPasswordChanged(state: unknown): boolean {
  return (
    typeof state === 'object' &&
    state !== null &&
    (state as Partial<PasswordChangedState>).passwordChanged === true
  )
}

function LoginPage() {
  usePageTitle('Sign in')
  const location = useLocation()
  const navigate = useNavigate()
  const { auth, signIn } = useAuth()
  const registeredEmail = readText(location.state, 'registeredEmail')
  const passwordChanged = readPasswordChanged(location.state)
  // After the sign-in: the page the user tried to open, or "My account".
  const destination = readText(location.state, 'from') ?? '/account'

  // Each useState keeps one value between renders, like a field of a class in C#.
  // Calling the "set" function changes the value and draws the page again.
  const [email, setEmail] = useState(registeredEmail ?? '')
  const [password, setPassword] = useState('')
  const [errors, setErrors] = useState<FormErrors<LoginField>>(emptyFormErrors)
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    // Without this, the browser would reload the page to send the form.
    event.preventDefault()
    setErrors(emptyFormErrors())
    setIsSubmitting(true)

    try {
      const response = await login({ email, password })
      signIn(response)
      // replace: the Back button does not return to the sign-in form.
      navigate(destination, { replace: true })
    } catch (caught) {
      setErrors(toFormErrors(caught, fieldByCode))
      setIsSubmitting(false)
    }
  }

  // A signed-in user does not need this form. The check comes after the hooks
  // (useState...), because React needs the same hooks in the same order on every render.
  if (auth.status === 'signedIn') {
    return <Navigate to={destination} replace />
  }

  return (
    <PageLayout>
      <Card className="auth-card">
        <h1>Sign in</h1>
        <p className="auth-subtitle">Access your documents.</p>

        {errors.form && <Alert variant="error">{errors.form}</Alert>}
        {!hasFormErrors(errors) && registeredEmail && (
          <Alert variant="success">Your account was created. Sign in to continue.</Alert>
        )}
        {!hasFormErrors(errors) && passwordChanged && (
          <Alert variant="success">
            Your password was changed. Sign in with your new password.
          </Alert>
        )}
        {!hasFormErrors(errors) &&
          !registeredEmail &&
          !passwordChanged &&
          auth.status === 'signedOut' &&
          auth.sessionExpired && <Alert variant="error">{sessionEnded}</Alert>}

        {/* noValidate turns off the browser checks, so the messages come
            from the API and look the same in every browser. */}
        <form className="auth-form" onSubmit={handleSubmit} noValidate>
          <Input
            label="Email"
            name="email"
            type="email"
            autoComplete="email"
            value={email}
            onChange={setEmail}
            error={errors.fields.email}
            disabled={isSubmitting}
          />
          <Input
            label="Password"
            name="password"
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={setPassword}
            error={errors.fields.password}
            disabled={isSubmitting}
          />
          <Button type="submit" variant="primary" disabled={isSubmitting}>
            {isSubmitting ? 'Signing in...' : 'Sign in'}
          </Button>
        </form>

        <MicrosoftSignInButton />

        <p className="auth-footer">
          Don't have an account? <Link to="/register">Create one</Link>
        </p>
      </Card>
    </PageLayout>
  )
}

export default LoginPage
