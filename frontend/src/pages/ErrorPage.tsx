import Button from '../shared/ui/Button.tsx'
import EmptyState from '../shared/ui/EmptyState.tsx'
import PageLayout from '../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../shared/ui/usePageTitle.ts'
import '../shared/ui/Button.css'
import './ErrorPage.css'

// Shown by ErrorBoundary when a page breaks. Both actions load the app again
// from the server, so nothing of the broken page stays in memory. The session
// survives, because the refresh token is kept in localStorage.
function ErrorPage() {
  usePageTitle('Something went wrong')

  return (
    <PageLayout>
      <EmptyState
        title="Something went wrong"
        headingLevel={1}
        action={
          <div className="error-page-actions">
            <Button variant="primary" onClick={() => window.location.reload()}>
              Reload the page
            </Button>
            {/* A plain link, not a router Link: it loads the app again. */}
            <a className="button button-secondary" href="/">
              Go to the home page
            </a>
          </div>
        }
      >
        This page stopped working. Reload it, or go to the home page.
      </EmptyState>
    </PageLayout>
  )
}

export default ErrorPage
