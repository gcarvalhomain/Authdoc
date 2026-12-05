import { useState, type SubmitEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { setPassword } from './api.ts'
import {
  emptyFormErrors,
  toFormErrors,
  type FieldByCode,
  type FormErrors,
} from '../../shared/errors/formErrors.ts'
import Alert from '../../shared/ui/Alert.tsx'
import Button from '../../shared/ui/Button.tsx'
import Card from '../../shared/ui/Card.tsx'
import Input from '../../shared/ui/Input.tsx'
import PageLayout from '../../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../../shared/ui/usePageTitle.ts'
import './AuthPage.css'

type PasswordField = 'newPassword' | 'confirmationPassword'

// The validation codes of POST /api/auth/password/set: the same password rules as the
// sign-up. PASSWORD_ALREADY_SET (the account has one already) shows at the top.
const fieldByCode: FieldByCode<PasswordField> = {
  PASSWORD_REQUIRED: 'newPassword',
  PASSWORD_TOO_SHORT: 'newPassword',
  PASSWORD_TOO_LONG: 'newPassword',
  PASSWORDS_DO_NOT_MATCH: 'confirmationPassword',
}

// What this page sends to the account page after a success.
export type PasswordSetState = { passwordSet: true }

// The first password of an account made with Sign in with Microsoft. It is a second way
// in: a work or school account stops working when the person leaves the organization,
// and then the email and this password still open the documents.
function SetPasswordPage() {
  usePageTitle('Set a password')
  const navigate = useNavigate()
  const [newPassword, setNewPassword] = useState('')
  const [confirmationPassword, setConfirmationPassword] = useState('')
  const [errors, setErrors] = useState<FormErrors<PasswordField>>(emptyFormErrors)
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    setErrors(emptyFormErrors())
    setIsSubmitting(true)

    try {
      await setPassword({ newPassword, confirmationPassword })
    } catch (caught) {
      setErrors(toFormErrors(caught, fieldByCode))
      setIsSubmitting(false)
      return
    }

    // Unlike a change, the session goes on: no other device could know a password
    // that did not exist. replace: the Back button does not return to this form.
    const state: PasswordSetState = { passwordSet: true }
    navigate('/account', { replace: true, state })
  }

  return (
    <PageLayout>
      <Card className="auth-card">
        <h1>Set a password</h1>
        <p className="auth-subtitle">
          Then you can also sign in with your email and this password, even without
          your Microsoft account.
        </p>

        {errors.form && <Alert variant="error">{errors.form}</Alert>}

        <form className="auth-form" onSubmit={handleSubmit} noValidate>
          <Input
            label="New password"
            name="newPassword"
            type="password"
            autoComplete="new-password"
            value={newPassword}
            onChange={setNewPassword}
            error={errors.fields.newPassword}
            disabled={isSubmitting}
          />
          <Input
            label="Confirm new password"
            name="confirmationPassword"
            type="password"
            autoComplete="new-password"
            value={confirmationPassword}
            onChange={setConfirmationPassword}
            error={errors.fields.confirmationPassword}
            disabled={isSubmitting}
          />
          <Button type="submit" variant="primary" disabled={isSubmitting}>
            {isSubmitting ? 'Setting password...' : 'Set password'}
          </Button>
        </form>

        <p className="auth-footer">
          <Link to="/account">Back to my account</Link>
        </p>
      </Card>
    </PageLayout>
  )
}

export default SetPasswordPage
