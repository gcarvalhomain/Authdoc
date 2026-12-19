import { startTransition, type ReactNode } from 'react'
import { Link, useNavigate } from 'react-router'
import { useAuth } from '../../features/auth/AuthContext.ts'
import Button from './Button.tsx'
import './PageLayout.css'

type PageLayoutProps = {
  children: ReactNode
}

// The frame of every page: the header with the logo on top,
// and the content of the page below it.
function PageLayout({ children }: PageLayoutProps) {
  const { auth, signOut } = useAuth()
  const navigate = useNavigate()

  function handleSignOut() {
    // React Router changes the address inside startTransition (an update with a
    // lower priority). If signOut ran outside it, React would first draw the old
    // page without a session, and RequireAuth would open the sign-in page.
    // In the same transition, React applies both changes in one render.
    startTransition(() => {
      signOut()
      navigate('/', { replace: true })
    })
  }

  return (
    <div className="page">
      <header className="page-header">
        <div className="page-header-content">
          <Link className="logo" to="/">
            {/* A shield with a keyhole: a safe place for documents. aria-hidden, because
                the text next to it already says the name to a screen reader. */}
            <svg className="logo-mark" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
              <path d="M12 2 4 5v6c0 5 3.4 9.4 8 11 4.6-1.6 8-6 8-11V5l-8-3Z" fill="currentColor" />
              <circle cx="12" cy="10.5" r="2.25" fill="var(--color-surface)" />
              <path d="M11 12h2l.6 4.5h-3.2L11 12Z" fill="var(--color-surface)" />
            </svg>
            Authdoc
          </Link>

          {auth.status === 'signedIn' && (
            <div className="page-header-user">
              <Link className="page-header-link" to="/documents">
                Documents
              </Link>
              {/* Only an admin sees the admin area. The API checks the role too. */}
              {auth.user.role === 'Admin' && (
                <Link className="page-header-link" to="/admin/users">
                  Users
                </Link>
              )}
              <Link className="page-header-name" to="/account">
                {auth.user.name}
              </Link>
              <Button onClick={handleSignOut}>Sign out</Button>
            </div>
          )}
        </div>
      </header>

      <main className="page-content">{children}</main>
    </div>
  )
}

export default PageLayout
