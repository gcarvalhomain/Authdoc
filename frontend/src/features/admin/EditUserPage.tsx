import { useEffect, useState, type SubmitEvent } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router'
import { getUser, updateUser } from './api.ts'
import { readUsersReturnTo } from './adminHelpers.ts'
import type { UsersListState } from './UsersPage.tsx'
import { getErrorMessage } from '../../shared/errors/errorMessages.ts'
import {
  emptyFormErrors,
  toFormErrors,
  type FieldByCode,
  type FormErrors,
} from '../../shared/errors/formErrors.ts'
import type { UserResponse } from '../../api/types.ts'
import Alert from '../../shared/ui/Alert.tsx'
import Button from '../../shared/ui/Button.tsx'
import Card from '../../shared/ui/Card.tsx'
import Input from '../../shared/ui/Input.tsx'
import PageLayout from '../../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../../shared/ui/usePageTitle.ts'
import '../auth/AuthPage.css'

// The ids of the API are GUIDs. Any other text gets "User not found" without a call.
const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const userNotFound = 'User not found'

type UserField = 'name' | 'email'

// The validation codes of PUT /api/users/{id}. Any other code, like
// USER_NOT_FOUND, shows at the top of the form.
const fieldByCode: FieldByCode<UserField> = {
  NAME_REQUIRED: 'name',
  NAME_TOO_LONG: 'name',
  EMAIL_REQUIRED: 'email',
  EMAIL_INVALID: 'email',
  EMAIL_ALREADY_IN_USE: 'email',
}

// The answer of the request that loads the user, with the id it belongs to.
type LoadResult =
  | { id: string; status: 'loaded'; user: UserResponse }
  | { id: string; status: 'error'; message: string }

// An admin changes the name and the email of a user. The role has its own button
// on the list, because the API changes it on its own route.
function EditUserPage() {
  usePageTitle('Edit user')
  const id = useParams().id ?? ''
  const navigate = useNavigate()
  const returnTo = readUsersReturnTo(useLocation().state)

  const isValidId = guidPattern.test(id)
  const [result, setResult] = useState<LoadResult | null>(null)

  useEffect(() => {
    if (!isValidId) {
      return
    }

    let ignore = false
    getUser(id)
      .then((user) => {
        if (!ignore) {
          setResult({ id, status: 'loaded', user })
        }
      })
      .catch((caught: unknown) => {
        if (!ignore) {
          setResult({ id, status: 'error', message: getErrorMessage(caught) })
        }
      })

    return () => {
      ignore = true
    }
  }, [id, isValidId])

  const current: LoadResult | null = !isValidId
    ? { id, status: 'error', message: userNotFound }
    : result?.id === id
      ? result
      : null

  return (
    <PageLayout>
      <Card className="auth-card">
        <h1>Edit user</h1>

        {!current && <p>Loading user...</p>}

        {current?.status === 'error' && <Alert variant="error">{current.message}</Alert>}

        {current?.status === 'loaded' && (
          // key: another user gets a new form, with its own values.
          <EditUserForm
            key={current.user.id}
            user={current.user}
            onSaved={(name) => {
              const state: UsersListState = { message: `${name} was updated.` }
              navigate(returnTo, { state })
            }}
            onCancel={() => navigate(returnTo)}
          />
        )}

        <p className="auth-footer">
          <Link to={returnTo}>Back to users</Link>
        </p>
      </Card>
    </PageLayout>
  )
}

type EditUserFormProps = {
  user: UserResponse
  onSaved: (name: string) => void
  onCancel: () => void
}

function EditUserForm({ user, onSaved, onCancel }: EditUserFormProps) {
  const [name, setName] = useState(user.name)
  const [email, setEmail] = useState(user.email)
  const [errors, setErrors] = useState<FormErrors<UserField>>(emptyFormErrors)
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    setErrors(emptyFormErrors())
    setIsSubmitting(true)

    let saved: UserResponse
    try {
      // The API trims the name and lowercases the email before it saves them.
      saved = await updateUser(user.id, { name, email })
    } catch (caught) {
      setErrors(toFormErrors(caught, fieldByCode))
      setIsSubmitting(false)
      return
    }
    onSaved(saved.name)
  }

  return (
    <>
      {errors.form && <Alert variant="error">{errors.form}</Alert>}

      <form className="auth-form" onSubmit={handleSubmit} noValidate>
        <Input
          label="Name"
          name="name"
          autoComplete="off"
          value={name}
          onChange={setName}
          error={errors.fields.name}
          disabled={isSubmitting}
        />
        <Input
          label="Email"
          name="email"
          type="email"
          autoComplete="off"
          value={email}
          onChange={setEmail}
          error={errors.fields.email}
          disabled={isSubmitting}
        />
        <Button type="submit" variant="primary" disabled={isSubmitting}>
          {isSubmitting ? 'Saving...' : 'Save changes'}
        </Button>
        <Button disabled={isSubmitting} onClick={onCancel}>
          Cancel
        </Button>
      </form>
    </>
  )
}

export default EditUserPage
