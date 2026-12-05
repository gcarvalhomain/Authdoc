import { useCallback, useEffect, useRef, useState, type SubmitEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../../api/client.ts'
import type { LoginResponse } from '../../api/types.ts'
import { exchangeMicrosoftResult, linkMicrosoft } from './api.ts'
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

// Where the API sends the person back after Microsoft, always with a fragment (the part
// after #, which the browser never sends to a server):
// - #result=<code>: a one-time code that this page trades for a session;
// - #error=<reason>: the sign-in did not finish (see errorMessages below).
const pagePath = '/sign-in/microsoft'

// The reasons of #error=, as the API writes them (MicrosoftSignInErrors in the API).
const errorMessages: Record<string, string> = {
  cancelled: 'You cancelled the sign-in with Microsoft.',
  unavailable:
    'Sign in with Microsoft is not available right now. Please sign in with your email and password.',
  email_not_verified:
    'Microsoft did not confirm the email address of this account, so Authdoc cannot use it. Use another Microsoft account, or sign in with your email and password.',
  failed: 'The sign-in with Microsoft did not work. Please try again.',
}

// What the page shows: the trade in progress, the password form of an account that
// already uses the email, or a message with a way back to the sign-in page.
type View =
  | { kind: 'working' }
  | { kind: 'link'; result: string; email: string }
  | { kind: 'error'; message: string }

type LinkField = 'password'

// A wrong password is INVALID_CREDENTIALS, which goes to the top of the form.
const fieldByCode: FieldByCode<LinkField> = {
  PASSWORD_REQUIRED: 'password',
}

type Fragment = {
  result: string | null
  error: string | null
}

// window.location, not useLocation(): the page reads the fragment once, on its first
// render, and removes it right after (see the effect).
function readFragment(): Fragment {
  const fragment = new URLSearchParams(window.location.hash.slice(1))
  return { result: fragment.get('result'), error: fragment.get('error') }
}

// With a result, the page starts the trade. Without one, it already knows the message:
// the reason of #error=, or "failed" for a reload of this page or an old bookmark.
function firstView(fragment: Fragment): View {
  if (fragment.result) {
    return { kind: 'working' }
  }

  return { kind: 'error', message: errorMessages[fragment.error ?? ''] ?? errorMessages.failed }
}

function MicrosoftCallbackPage() {
  usePageTitle('Sign in with Microsoft')
  const navigate = useNavigate()
  const { signIn } = useAuth()
  // A function in useState runs only on the first render, so the fragment is read once.
  const [fragment] = useState(readFragment)
  const [view, setView] = useState<View>(() => firstView(fragment))
  const [password, setPassword] = useState('')
  const [errors, setErrors] = useState<FormErrors<LinkField>>(emptyFormErrors)
  const [isSubmitting, setIsSubmitting] = useState(false)
  // A result works only once. In development React runs every effect twice on purpose
  // (StrictMode), and a second trade would fail and show an error over the first one.
  // A ref keeps its value across those runs, so only the first one does the work.
  const started = useRef(false)

  // useCallback keeps the same function between renders while signIn and navigate stay
  // the same, so the effect below does not run again only because finish was rebuilt.
  const finish = useCallback(
    (session: LoginResponse) => {
      signIn(session)
      // replace: the Back button does not return to this page.
      navigate('/documents', { replace: true })
    },
    [navigate, signIn],
  )

  useEffect(() => {
    if (started.current) {
      return
    }
    started.current = true

    // Removes the code from the address bar and from the browser history at once, so a
    // reload or the Back button does not show it or try it again.
    navigate(pagePath, { replace: true })

    const result = fragment.result
    if (!result) {
      return
    }

    exchangeMicrosoftResult(result).then(finish, (caught: unknown) => {
      if (caught instanceof ApiError && caught.code === 'ACCOUNT_LINK_REQUIRED' && caught.email) {
        // The same result goes with the password: the API keeps it for the link.
        setView({ kind: 'link', result, email: caught.email })
      } else {
        setView({ kind: 'error', message: getErrorMessage(caught) })
      }
    })
  }, [finish, fragment, navigate])

  async function handleLink(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    if (view.kind !== 'link') {
      return
    }

    setErrors(emptyFormErrors())
    setIsSubmitting(true)
    try {
      finish(await linkMicrosoft(view.result, password))
    } catch (caught) {
      setErrors(toFormErrors(caught, fieldByCode))
      setIsSubmitting(false)
    }
  }

  return (
    <PageLayout>
      <Card className="auth-card">
        <h1>Sign in with Microsoft</h1>

        {view.kind === 'working' && <Spinner label="Finishing the sign-in..." />}

        {view.kind === 'error' && (
          <>
            <Alert variant="error">{view.message}</Alert>
            <p className="auth-footer">
              <Link to="/login">Back to sign in</Link>
            </p>
          </>
        )}

        {view.kind === 'link' && (
          <>
            <p className="auth-subtitle">
              An Authdoc account already uses <strong>{view.email}</strong>. Enter its password
              once to connect Microsoft. After that, you can sign in with either one.
            </p>

            {errors.form && <Alert variant="error">{errors.form}</Alert>}

            <form className="auth-form" onSubmit={handleLink} noValidate>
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
                {isSubmitting ? 'Connecting...' : 'Connect'}
              </Button>
            </form>

            <p className="auth-footer">
              Not your account? <Link to="/login">Back to sign in</Link>
            </p>
          </>
        )}
      </Card>
    </PageLayout>
  )
}

export default MicrosoftCallbackPage
