import { Link } from 'react-router'
import { useAuth } from '../features/auth/AuthContext.ts'
import Badge from '../shared/ui/Badge.tsx'
import Card from '../shared/ui/Card.tsx'
import PageLayout from '../shared/ui/PageLayout.tsx'
import '../shared/ui/Button.css'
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

function HomePage() {
  const { auth } = useAuth()

  if (auth.status === 'signedIn') {
    return (
      <PageLayout>
        <section className="home-welcome">
          <h1>Welcome back, {auth.user.name}</h1>
          <p className="home-lead">Your documents are organized and in one place.</p>
          <div className="home-actions">
            <Link className="button button-primary" to="/documents">
              My documents
            </Link>
            <Link className="button button-secondary" to="/account">
              My account
            </Link>
          </div>
        </section>
      </PageLayout>
    )
  }

  return (
    <PageLayout>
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
            A copy when you need it <Badge>Coming soon</Badge>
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

export default HomePage
