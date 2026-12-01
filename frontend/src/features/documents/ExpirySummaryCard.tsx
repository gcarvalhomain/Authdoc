import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import type { DocumentSummaryResponse } from '../../api/types.ts'
import Badge from '../../shared/ui/Badge.tsx'
import Card from '../../shared/ui/Card.tsx'
import Spinner from '../../shared/ui/Spinner.tsx'
import { getDocumentSummary } from './api.ts'
import {
  attentionListPath,
  daysLeftText,
  statusBadge,
  type DocumentFormState,
} from './documentHelpers.ts'
import './ExpirySummaryCard.css'

type SummaryState =
  | { status: 'loading' }
  | { status: 'loaded'; data: DocumentSummaryResponse }
  | { status: 'failed' }

// After Save or Cancel on the edit page, the user lands on the documents that
// still need attention, not on the whole list.
const formState: DocumentFormState = { returnTo: attentionListPath }

// The state of the vault on the Home page: the documents that need attention first,
// or one line saying that everything is valid.
// It is calculated by the API on every visit, so it cannot be dismissed:
// it goes away when the user updates or deletes the documents.
function ExpirySummaryCard() {
  const [state, setState] = useState<SummaryState>({ status: 'loading' })

  useEffect(() => {
    // The user can leave the Home page before the answer arrives.
    let ignore = false
    getDocumentSummary()
      .then((data) => {
        if (!ignore) {
          setState({ status: 'loaded', data })
        }
      })
      .catch(() => {
        if (!ignore) {
          setState({ status: 'failed' })
        }
      })

    return () => {
      ignore = true
    }
  }, [])

  if (state.status === 'loading') {
    return (
      <div className="expiry-summary-loading">
        <Spinner label="Checking your documents..." />
      </div>
    )
  }

  // A failed call shows nothing, so the Home page keeps working without the card.
  // Without documents, the welcome text already invites the user to add one.
  if (state.status === 'failed' || state.data.total === 0) {
    return null
  }

  const { expired, expiringSoon, needsAttention } = state.data

  if (needsAttention.length === 0) {
    return (
      <Card className="expiry-summary expiry-summary-valid">
        <Badge variant="success">Valid</Badge>
        <p>All your documents are valid.</p>
      </Card>
    )
  }

  return (
    <section aria-labelledby="expiry-summary-title">
      <Card className="expiry-summary">
        <h2 id="expiry-summary-title" className="expiry-summary-title">
          Needs attention
        </h2>

        <p className="expiry-summary-counts">
          {expired > 0 && <Badge variant="danger">{expired} expired</Badge>}
          {expiringSoon > 0 && <Badge variant="warning">{expiringSoon} expiring soon</Badge>}
        </p>

        <ul className="expiry-summary-list">
          {needsAttention.map((item) => {
            const badge = statusBadge(item.status)
            return (
              <li key={item.id} className="expiry-summary-item">
                <div className="expiry-summary-item-text">
                  <Link to={`/documents/${item.id}/edit`} state={formState}>
                    {item.name}
                  </Link>
                  <span className="expiry-summary-days">{daysLeftText(item.daysLeft)}</span>
                </div>
                <Badge variant={badge.variant}>{badge.label}</Badge>
              </li>
            )
          })}
        </ul>

        <Link className="expiry-summary-more" to={attentionListPath}>
          See the documents that need attention <span aria-hidden="true">→</span>
        </Link>
      </Card>
    </section>
  )
}

export default ExpirySummaryCard
