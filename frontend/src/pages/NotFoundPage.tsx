import { Link } from 'react-router'
import EmptyState from '../shared/ui/EmptyState.tsx'
import PageLayout from '../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../shared/ui/usePageTitle.ts'
import '../shared/ui/Button.css'

function NotFoundPage() {
  usePageTitle('Page not found')
  return (
    <PageLayout>
      <EmptyState
        title="Page not found"
        headingLevel={1}
        action={
          <Link className="button button-primary" to="/">
            Go to the home page
          </Link>
        }
      >
        The page you are looking for does not exist.
      </EmptyState>
    </PageLayout>
  )
}

export default NotFoundPage
