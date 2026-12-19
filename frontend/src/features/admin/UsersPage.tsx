import { useEffect, useRef, useState } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router'
import { changeUserRole, deleteUser, listUsers } from './api.ts'
import { otherRole, pageAfterDelete, roleActionLabel, roleChangedMessage } from './adminHelpers.ts'
import { useAuth } from '../auth/AuthContext.ts'
import { readMessage, readPage, type DocumentsListState } from '../documents/documentHelpers.ts'
import { getErrorMessage } from '../../shared/errors/errorMessages.ts'
import type { PagedResponse, UserResponse } from '../../api/types.ts'
import Alert from '../../shared/ui/Alert.tsx'
import Badge from '../../shared/ui/Badge.tsx'
import Button from '../../shared/ui/Button.tsx'
import Card from '../../shared/ui/Card.tsx'
import EmptyState from '../../shared/ui/EmptyState.tsx'
import PageLayout from '../../shared/ui/PageLayout.tsx'
import Spinner from '../../shared/ui/Spinner.tsx'
import { usePageTitle } from '../../shared/ui/usePageTitle.ts'
import '../../shared/ui/Button.css'
import './UsersPage.css'

// The message that the edit page, a role change or a delete leaves for the list.
// It has the same shape as the one of the documents list, so readMessage reads both.
export type UsersListState = DocumentsListState

function formatDate(value: string): string {
  return new Date(value).toLocaleDateString('en-US', { dateStyle: 'medium' })
}

// The answer of one request, with the page and the attempt it belongs to.
type ListResult = { page: number; attempt: number } & (
  | { status: 'loaded'; data: PagedResponse<UserResponse> }
  | { status: 'error'; message: string }
)

// The admin area: every user of Authdoc, 10 per page, the oldest account first.
function UsersPage() {
  usePageTitle('Users')
  const { auth } = useAuth()
  // RequireAdmin only draws this page for a signed-in admin.
  const currentUserId = auth.status === 'signedIn' ? auth.user.id : null

  // The page number lives in the address (?page=2), like in the documents list.
  const [searchParams, setSearchParams] = useSearchParams()
  const page = readPage(searchParams.get('page'))
  const location = useLocation()
  const message = readMessage(location.state)

  // A new attempt loads the list again: "Try again", or after a change.
  const [attempt, setAttempt] = useState(0)
  const [result, setResult] = useState<ListResult | null>(null)

  useEffect(() => {
    // If the page changes before the answer arrives, ignore the old answer.
    let ignore = false
    listUsers(page)
      .then((data) => {
        if (!ignore) {
          setResult({ page, attempt, status: 'loaded', data })
        }
      })
      .catch((caught: unknown) => {
        if (!ignore) {
          setResult({ page, attempt, status: 'error', message: getErrorMessage(caught) })
        }
      })

    return () => {
      ignore = true
    }
  }, [page, attempt])

  // The delete has two clicks: "Delete" asks in the card (confirmingId), and the
  // second "Delete" sends the call. busyId is the user of the call on its way, so
  // its buttons cannot send a second one.
  const [confirmingId, setConfirmingId] = useState<string | null>(null)
  const [busyId, setBusyId] = useState<string | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)

  // False after the user leaves the page: a late answer must not change the address.
  const isMounted = useRef(true)
  useEffect(() => {
    isMounted.current = true
    return () => {
      isMounted.current = false
    }
  }, [])

  function goToPage(newPage: number, state?: UsersListState) {
    setConfirmingId(null)
    setActionError(null)
    // Page 1 is the default, so the address stays /admin/users.
    const params: Record<string, string> = newPage === 1 ? {} : { page: String(newPage) }
    // replace + state: the message goes with the address, without a new history entry.
    setSearchParams(params, state && { replace: true, state })
  }

  // Runs a change, then shows its message and loads the list again.
  // An error (LAST_ADMIN, the user was already deleted...) shows the API message.
  async function runAction(user: UserResponse, action: () => Promise<number>) {
    setActionError(null)
    setBusyId(user.id)
    let newPage: number
    try {
      newPage = await action()
    } catch (caught) {
      if (isMounted.current) {
        setActionError(getErrorMessage(caught))
        setBusyId(null)
        setConfirmingId(null)
      }
      return
    }
    if (!isMounted.current) {
      return
    }
    setBusyId(null)
    setAttempt((value) => value + 1)
    return newPage
  }

  async function handleRoleChange(user: UserResponse) {
    const newRole = otherRole(user.role)
    const newPage = await runAction(user, async () => {
      await changeUserRole(user.id, newRole)
      return page
    })
    if (newPage !== undefined) {
      goToPage(newPage, { message: roleChangedMessage(user.name, newRole) })
    }
  }

  async function handleDelete(user: UserResponse, itemsOnPage: number) {
    const newPage = await runAction(user, async () => {
      await deleteUser(user.id)
      return pageAfterDelete(page, itemsOnPage)
    })
    if (newPage !== undefined) {
      goToPage(newPage, { message: `${user.name} was deleted.` })
    }
  }

  // An answer of another page or attempt is old: the new one is on its way.
  const current = result?.page === page && result.attempt === attempt ? result : null

  return (
    <PageLayout>
      <h1>Users</h1>
      <p className="users-intro">
        Every account of Authdoc. You can edit a user, change their role or delete them.
      </p>

      {message && !actionError && <Alert variant="success">{message}</Alert>}
      {actionError && <Alert variant="error">{actionError}</Alert>}

      {!current && (
        <div className="users-loading">
          <Spinner label="Loading users..." />
        </div>
      )}

      {current?.status === 'error' && (
        <div className="users-error">
          <Alert variant="error">{current.message}</Alert>
          <Button onClick={() => setAttempt((value) => value + 1)}>Try again</Button>
        </div>
      )}

      {current?.status === 'loaded' && current.data.items.length === 0 && (
        // An old link to a page after the last one, like ?page=99.
        <EmptyState
          title="This page has no users"
          action={<Button onClick={() => goToPage(1)}>Go to page 1</Button>}
        />
      )}

      {current?.status === 'loaded' && current.data.items.length > 0 && (
        <>
          <ul className="users-list">
            {current.data.items.map((user) => (
              <li key={user.id}>
                <Card className="user-card">
                  <div className="user-card-top">
                    <h2 className="user-card-name">{user.name}</h2>
                    <Badge variant={user.role === 'Admin' ? 'warning' : 'neutral'}>
                      {user.role}
                    </Badge>
                  </div>
                  <p className="user-card-email">{user.email}</p>
                  <p className="user-card-date">Created {formatDate(user.createdAt)}</p>

                  {user.id === currentUserId ? (
                    // The API does not let an admin change their own role or delete
                    // themselves, and their own name and email are on the Account page.
                    <p className="user-card-self">
                      This is you. <Link to="/account">Go to your account</Link>
                    </p>
                  ) : confirmingId === user.id ? (
                    <div className="user-card-confirm" role="group" aria-label={`Delete ${user.name}`}>
                      <p>Delete {user.name}, their documents and files? This cannot be undone.</p>
                      <div className="user-card-actions">
                        <Button
                          variant="danger"
                          autoFocus
                          disabled={busyId === user.id}
                          onClick={() => handleDelete(user, current.data.items.length)}
                        >
                          {busyId === user.id ? 'Deleting...' : 'Delete'}
                        </Button>
                        <Button disabled={busyId === user.id} onClick={() => setConfirmingId(null)}>
                          Cancel
                        </Button>
                      </div>
                    </div>
                  ) : (
                    <div className="user-card-actions">
                      <Link
                        className="button button-secondary"
                        to={`/admin/users/${user.id}/edit`}
                        state={{ returnTo: location.pathname + location.search }}
                        aria-label={`Edit ${user.name}`}
                      >
                        Edit
                      </Link>
                      <Button
                        disabled={busyId !== null}
                        ariaLabel={`${roleActionLabel(user.role)}: ${user.name}`}
                        onClick={() => handleRoleChange(user)}
                      >
                        {busyId === user.id ? 'Saving...' : roleActionLabel(user.role)}
                      </Button>
                      <Button
                        variant="danger"
                        disabled={busyId !== null}
                        ariaLabel={`Delete ${user.name}`}
                        onClick={() => {
                          setActionError(null)
                          setConfirmingId(user.id)
                        }}
                      >
                        Delete
                      </Button>
                    </div>
                  )}
                </Card>
              </li>
            ))}
          </ul>

          {current.data.totalPages > 1 && (
            <nav className="users-pagination" aria-label="Pages">
              <Button disabled={current.data.page <= 1} onClick={() => goToPage(current.data.page - 1)}>
                Previous
              </Button>
              <span>
                Page {current.data.page} of {current.data.totalPages}
              </span>
              <Button
                disabled={current.data.page >= current.data.totalPages}
                onClick={() => goToPage(current.data.page + 1)}
              >
                Next
              </Button>
            </nav>
          )}
        </>
      )}
    </PageLayout>
  )
}

export default UsersPage
