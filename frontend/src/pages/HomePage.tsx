import { useEffect, useState } from 'react'
import { Link, useLocation } from 'react-router'
import type { UserResponse } from '../api/types.ts'
import { useAuth } from '../features/auth/AuthContext.ts'
import type { AccountDeletedState } from '../features/auth/DeleteAccountPage.tsx'
import ExpirySummaryCard from '../features/documents/ExpirySummaryCard.tsx'
import { useDocumentSummary } from '../features/documents/useDocumentSummary.ts'
import Alert from '../shared/ui/Alert.tsx'
import Badge from '../shared/ui/Badge.tsx'
import Card from '../shared/ui/Card.tsx'
import PageLayout from '../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../shared/ui/usePageTitle.ts'
import '../shared/ui/Button.css'
import { isReturningUser, markHomeSeen } from './welcome.ts'
import './HomePage.css'

type PreviewDocument = {
  name: string
  detail: string
  status: { label: string; variant: 'success' | 'warning' | 'danger' }
}

// Made-up documents that show the idea of the vault at a glance. They are not real data.
const previewDocuments: PreviewDocument[] = [
  { name: 'Passport', detail: 'Expires on Mar 9, 2032', status: { label: 'Valid', variant: 'success' } },
  { name: "Driver's license", detail: 'Expires in 12 days', status: { label: 'Expiring soon', variant: 'warning' } },
  { name: 'Citizen card', detail: 'Expired 3 months ago', status: { label: 'Expired', variant: 'danger' } },
]

// True only for the exact value that the delete account page sends.
function readAccountDeleted(state: unknown): boolean {
  return (
    typeof state === 'object' &&
    state !== null &&
    (state as Partial<AccountDeletedState>).accountDeleted === true
  )
}

function HomePage() {
  usePageTitle()
  const { auth } = useAuth()
  const location = useLocation()

  if (auth.status === 'signedIn') {
    return <SignedInHome user={auth.user} />
  }

  return (
    <PageLayout>
      {readAccountDeleted(location.state) && (
        <Alert variant="success">
          Your account was deleted, with all your documents and files.
        </Alert>
      )}
      <section className="home-hero">
        <div>
          <p className="home-eyebrow">Personal document vault</p>
          <h1 className="home-title">Your documents, organized and safe.</h1>
          <p className="home-lead">
            Keep the details of every ID, passport and card in one private place, and see at once
            which documents expire soon.
          </p>
          <div className="home-actions">
            <Link className="button button-primary" to="/register">
              Create account
            </Link>
            <Link className="button button-secondary" to="/login">
              Sign in
            </Link>
          </div>
        </div>

        {/* A picture of the idea, made of components. A screen reader reads the caption. */}
        <figure className="home-preview">
          <figcaption className="home-preview-caption">Example</figcaption>
          <ul className="home-preview-list">
            {previewDocuments.map((item) => (
              <li key={item.name}>
                <Card className="home-preview-card">
                  <div>
                    <p className="home-preview-name">{item.name}</p>
                    <p className="home-preview-detail">{item.detail}</p>
                  </div>
                  <Badge variant={item.status.variant}>{item.status.label}</Badge>
                </Card>
              </li>
            ))}
          </ul>
        </figure>
      </section>

      <section className="home-features" aria-labelledby="home-features-title">
        <h2 id="home-features-title" className="visually-hidden">
          What Authdoc does
        </h2>
        <Card>
          <h3>Everything in one place</h3>
          <p>Each document keeps its type, number and dates, organized like the physical one.</p>
        </Card>
        <Card>
          <h3>
            A copy when you need it
          </h3>
          <p>Keep a PDF or a photo of each document, ready to download and print if you lose the original.</p>
        </Card>
        <Card>
          <h3>Only yours</h3>
          <p>Each person sees only their own documents. Not even an admin can open them.</p>
        </Card>
      </section>
    </PageLayout>
  )
}

type SignedInHomeProps = {
  user: UserResponse
}

// The Home page of a signed-in user. It is its own component because it uses
// hooks, and React needs the same hooks on every render: HomePage returns early
// for a signed-in user, so the hooks cannot live there.
function SignedInHome({ user }: SignedInHomeProps) {
  // Decided once, when the page opens. The mark below would otherwise turn
  // "Welcome" into "Welcome back" while the person is still reading it.
  const [isReturning] = useState(() => isReturningUser(user))

  useEffect(() => {
    markHomeSeen(user.id)
  }, [user.id])

  const summary = useDocumentSummary()

  // The invite to add a document only when the user has none. The summary knows it;
  // while it loads, or when it fails, the first visit is the best guess.
  const hasDocuments = summary.status === 'loaded' ? summary.data.total > 0 : isReturning

  return (
    <PageLayout>
      <section className="home-welcome">
        <h1>
          {isReturning ? 'Welcome back' : 'Welcome'}, {user.name}
        </h1>
        <p className="home-lead">
          {hasDocuments
            ? 'Your documents are organized and in one place.'
            : 'Add your first document to keep it organized and see when it expires.'}
        </p>
        <div className="home-actions">
          <Link className="button button-primary" to="/documents">
            My documents
          </Link>
          <Link className="button button-secondary" to="/account">
            My account
          </Link>
        </div>
      </section>

      {/* The documents that expired or expire soon, from the API on every visit. */}
      <ExpirySummaryCard summary={summary} />
    </PageLayout>
  )
}

export default HomePage
