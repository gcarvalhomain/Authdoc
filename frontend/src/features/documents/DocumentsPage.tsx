import { useEffect, useRef, useState } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router'
import { ApiError } from '../../api/client.ts'
import {
  attentionStatuses,
  deleteDocument,
  documentsPageSize,
  getDocumentSummary,
  getDocumentTypes,
  listDocuments,
} from './api.ts'
import { getErrorMessage } from '../../shared/errors/errorMessages.ts'
import type {
  CountryOption,
  DocumentResponse,
  DocumentSummaryResponse,
  PagedResponse,
} from '../../api/types.ts'
import Alert from '../../shared/ui/Alert.tsx'
import Badge from '../../shared/ui/Badge.tsx'
import Button from '../../shared/ui/Button.tsx'
import Card from '../../shared/ui/Card.tsx'
import EmptyState from '../../shared/ui/EmptyState.tsx'
import PageLayout from '../../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../../shared/ui/usePageTitle.ts'
import Spinner from '../../shared/ui/Spinner.tsx'
import '../../shared/ui/Button.css'
import {
  attentionCountsText,
  attentionFilter,
  attentionListPath,
  describeDocument,
  formatFileSize,
  readMessage,
  statusBadge,
  type DocumentFormState,
  type DocumentsListState,
} from './documentHelpers.ts'
import './DocumentsPage.css'

// Reads the page number from the address (?page=2).
// A missing or wrong value ("abc", "0", "-1", "2.5") means page 1.
function readPage(value: string | null): number {
  const page = Number(value)
  return Number.isInteger(page) && page >= 1 ? page : 1
}

// Formats a date without a time, like "2026-11-15" (DateOnly in C#).
// JavaScript reads that text as midnight in UTC. Shown in the local time zone,
// it would be the day before in Brazil (UTC-3), so the format uses UTC too.
function formatDateOnly(value: string): string {
  return new Date(value).toLocaleDateString('en-US', { dateStyle: 'medium', timeZone: 'UTC' })
}

// What one request asked for: the page, the view and the attempt.
type ListRequest = { page: number; isAttention: boolean; attempt: number }

// The answer of one request, with the request it belongs to.
type ListResult = ListRequest &
  (
    | { status: 'loaded'; data: PagedResponse<DocumentResponse> }
    | { status: 'error'; message: string }
  )

// The summary of one attempt, for the attention line above the cards.
type SummaryResult = { attempt: number; data: DocumentSummaryResponse }

function DocumentsPage() {
  // useSearchParams works like useState, but the value lives in the address.
  // So a reload, the Back button and a shared link all keep the same page and view.
  const [searchParams, setSearchParams] = useSearchParams()
  const page = readPage(searchParams.get('page'))
  // ?filter=attention: only the expired and expiring soon documents.
  // Any other value shows all of them, like a wrong ?page shows page 1.
  const isAttention = searchParams.get('filter') === attentionFilter
  usePageTitle(isAttention ? 'Needs attention' : 'My documents')

  // The form sends a message here after a save, like "Document added.".
  // A click on Previous or Next opens a new address without it, so it goes away.
  const location = useLocation()
  const message = readMessage(location.state)
  // The form goes back to this exact list page after Save or Cancel.
  const formState: DocumentFormState = { returnTo: location.pathname + location.search }

  // "Try again" adds 1 here. The number is in the effect's list below,
  // so a new number sends the same request once more.
  const [attempt, setAttempt] = useState(0)
  const [result, setResult] = useState<ListResult | null>(null)

  // [page, isAttention, attempt]: the effect runs again when the page or the view
  // in the address changes, or when the user clicks "Try again".
  useEffect(() => {
    // If the address changes before the answer arrives, ignore the old answer.
    let ignore = false
    const request: ListRequest = { page, isAttention, attempt }
    listDocuments(page, documentsPageSize, isAttention ? attentionStatuses : [])
      .then((data) => {
        if (!ignore) {
          setResult({ ...request, status: 'loaded', data })
        }
      })
      .catch((caught: unknown) => {
        if (!ignore) {
          setResult({ ...request, status: 'error', message: getErrorMessage(caught) })
        }
      })

    return () => {
      ignore = true
    }
  }, [page, isAttention, attempt])

  // The counts for the line "1 expired and 2 expiring soon. Show them", only in the
  // view of all the documents. It loads again with the list (attempt), so a delete
  // updates the counts too. If the call fails, the line is not shown.
  const [summary, setSummary] = useState<SummaryResult | null>(null)
  useEffect(() => {
    if (isAttention) {
      return
    }

    let ignore = false
    getDocumentSummary()
      .then((data) => {
        if (!ignore) {
          setSummary({ attempt, data })
        }
      })
      .catch(() => {
        // Nothing to show: the list works without the line.
      })

    return () => {
      ignore = true
    }
  }, [isAttention, attempt])

  // The countries and types, only to show "Passport" instead of PASSPORT.
  // The list does not wait for them: without them (still loading, or the call
  // failed) the cards show the codes, and the page keeps working.
  const [countries, setCountries] = useState<CountryOption[] | null>(null)
  useEffect(() => {
    let ignore = false
    getDocumentTypes()
      .then((response) => {
        if (!ignore) {
          setCountries(response.countries)
        }
      })
      .catch(() => {
        // Nothing to show: the codes are a good enough fallback.
      })

    return () => {
      ignore = true
    }
  }, [])

  // The delete has two clicks: "Delete" opens a question in the card (confirmingId),
  // and the second "Delete" sends the call (deletingId while it waits).
  const [confirmingId, setConfirmingId] = useState<string | null>(null)
  const [deletingId, setDeletingId] = useState<string | null>(null)
  const [deleteError, setDeleteError] = useState<string | null>(null)

  // False after the user leaves the page. A delete answer that arrives later
  // must not bring the user back to the list.
  const isMounted = useRef(true)
  useEffect(() => {
    isMounted.current = true
    return () => {
      isMounted.current = false
    }
  }, [])

  function goToPage(newPage: number, state?: DocumentsListState) {
    // A question or an error of the old page does not belong to the new one.
    setConfirmingId(null)
    setDeleteError(null)
    // The view stays the same. Page 1 is the default, so the address stays clean:
    // /documents, or /documents?filter=attention.
    const params: Record<string, string> = {}
    if (isAttention) {
      params.filter = attentionFilter
    }
    if (newPage !== 1) {
      params.page = String(newPage)
    }
    // replace + state: after a delete, the message goes with the address,
    // and the Back button does not show the deleted document again.
    setSearchParams(params, state && { replace: true, state })
  }

  async function handleDelete(document: DocumentResponse, itemsOnPage: number) {
    setDeleteError(null)
    setDeletingId(document.id)

    let message = 'Document deleted.'
    try {
      await deleteDocument(document.id)
    } catch (caught) {
      // Already deleted (for example, in another tab): the goal is reached,
      // so the list only loads again. Any other error stays on this page.
      if (!(caught instanceof ApiError) || caught.code !== 'DOCUMENT_NOT_FOUND') {
        if (isMounted.current) {
          setDeleteError(getErrorMessage(caught))
          setDeletingId(null)
          setConfirmingId(null)
        }
        return
      }
      message = 'This document was already deleted.'
    }

    if (!isMounted.current) {
      return
    }

    setDeletingId(null)
    // The last document of a page leaves that page empty, so the list shows
    // the page before it. Page 1 stays page 1 (it shows "no documents yet").
    const newPage = itemsOnPage === 1 && page > 1 ? page - 1 : page
    goToPage(newPage, { message })
    // The address can stay the same (same page), so a new attempt makes the
    // list load again from the API.
    setAttempt((value) => value + 1)
  }

  // A result of another page, view or attempt is old: the answer for this one
  // is on its way. So "loading" is not a separate state: it is "no current result".
  const current =
    result?.page === page && result.isAttention === isAttention && result.attempt === attempt
      ? result
      : null

  // The line shows only the counts of this attempt, never old ones after a delete.
  const attentionCounts =
    !isAttention && summary?.attempt === attempt
      ? attentionCountsText(summary.data.expired, summary.data.expiringSoon)
      : ''

  return (
    <PageLayout>
      <div className="documents-header">
        <h1>{isAttention ? 'Needs attention' : 'My documents'}</h1>
        <Link className="button button-primary" to="/documents/new" state={formState}>
          Add document
        </Link>
      </div>

      {isAttention && (
        <p className="documents-view-text">
          Expired and expiring soon documents, the earliest expiry date first.{' '}
          <Link to="/documents">Show all documents</Link>
        </p>
      )}

      {/* Not role="alert": it is a part of the page, not news to announce. */}
      {attentionCounts && current?.status === 'loaded' && (
        <p className="documents-attention">
          {attentionCounts} <Link to={attentionListPath}>Show them</Link>
        </p>
      )}

      {message && !deleteError && <Alert variant="success">{message}</Alert>}
      {deleteError && <Alert variant="error">{deleteError}</Alert>}

      {!current && (
        <div className="documents-loading">
          <Spinner label="Loading documents..." />
        </div>
      )}

      {current?.status === 'error' && (
        <div className="documents-error">
          <Alert variant="error">{current.message}</Alert>
          <Button onClick={() => setAttempt((value) => value + 1)}>Try again</Button>
        </div>
      )}

      {current?.status === 'loaded' && (
        <DocumentsList
          data={current.data}
          isAttention={isAttention}
          countries={countries}
          formState={formState}
          onPageChange={goToPage}
          deleteState={{ confirmingId, deletingId }}
          onAskDelete={(id) => {
            setDeleteError(null)
            setConfirmingId(id)
          }}
          onCancelDelete={() => setConfirmingId(null)}
          onConfirmDelete={(document) => handleDelete(document, current.data.items.length)}
        />
      )}
    </PageLayout>
  )
}

type DeleteState = {
  confirmingId: string | null
  deletingId: string | null
}

type DocumentsListProps = {
  data: PagedResponse<DocumentResponse>
  // True in the "Needs attention" view, which has its own empty message.
  isAttention: boolean
  countries: CountryOption[] | null
  formState: DocumentFormState
  onPageChange: (page: number) => void
  deleteState: DeleteState
  onAskDelete: (id: string) => void
  onCancelDelete: () => void
  onConfirmDelete: (document: DocumentResponse) => void
}

// The part of the page after the answer arrives: the cards, or a message when
// there is nothing to show.
function DocumentsList({
  data,
  isAttention,
  countries,
  formState,
  onPageChange,
  deleteState,
  onAskDelete,
  onCancelDelete,
  onConfirmDelete,
}: DocumentsListProps) {
  // No document needs attention, for example after the last one was updated or deleted.
  if (data.totalCount === 0 && isAttention) {
    return (
      <div className="documents-empty">
        <EmptyState
          title="Nothing needs attention"
          action={
            <Link className="button button-primary" to="/documents">
              Show all documents
            </Link>
          }
        >
          None of your documents is expired or expires in the next 30 days.
        </EmptyState>
      </div>
    )
  }

  // The user has no documents at all.
  if (data.totalCount === 0) {
    return (
      <div className="documents-empty">
        <EmptyState
          title="You have no documents yet"
          action={
            <Link className="button button-primary" to="/documents/new" state={formState}>
              Add your first document
            </Link>
          }
        >
          Add the details of a document, like a passport or an ID card, and see when it expires.
        </EmptyState>
      </div>
    )
  }

  // The address asks for a page after the last one, for example ?page=99,
  // from an old link or after documents were deleted.
  if (data.items.length === 0) {
    return (
      <div className="documents-empty">
        <EmptyState
          title="This page has no documents"
          action={<Button onClick={() => onPageChange(1)}>Go to page 1</Button>}
        />
      </div>
    )
  }

  return (
    <>
      <ul className="documents-grid">
        {/* key tells React which card is which when the list changes. */}
        {data.items.map((document) => {
          const { countryName, typeLabel } = describeDocument(document, countries)
          const badge = statusBadge(document.status)
          return (
            <li key={document.id}>
              <Card className="document-card">
                <div className="document-card-top">
                  <p className="document-card-type">
                    {/* The code is for the eyes; a screen reader reads the country name. */}
                    <span className="document-card-country" title={countryName} aria-hidden="true">
                      {document.country}
                    </span>
                    <span className="visually-hidden">{countryName}, </span>
                    {typeLabel}
                  </p>
                  <Badge variant={badge.variant}>{badge.label}</Badge>
                </div>

                <h2 className="document-card-name">{document.name}</h2>
                <p className="document-card-number">{document.number}</p>

                <dl className="document-card-dates">
                  <div>
                    <dt>Issued</dt>
                    <dd>{formatDateOnly(document.issuedAt)}</dd>
                  </div>
                  <div>
                    <dt>Expires</dt>
                    <dd>{document.expiresAt ? formatDateOnly(document.expiresAt) : 'Never'}</dd>
                  </div>
                </dl>

                {/* Only information here; the file actions are on the edit page. */}
                <p className="document-card-file">
                  {document.file ? (
                    <>
                      <span className="document-card-file-name">{document.file.fileName}</span>
                      {' · '}
                      {formatFileSize(document.file.sizeBytes)}
                    </>
                  ) : (
                    'No file'
                  )}
                </p>

                <div className="document-card-actions">
                  <DocumentActions
                    document={document}
                    formState={formState}
                    deleteState={deleteState}
                    onAskDelete={onAskDelete}
                    onCancelDelete={onCancelDelete}
                    onConfirmDelete={onConfirmDelete}
                  />
                </div>
              </Card>
            </li>
          )
        })}
      </ul>

      {/* With one page only, the buttons would do nothing, so they are hidden. */}
      {data.totalPages > 1 && (
        <nav className="documents-pagination" aria-label="Pages">
          <Button disabled={data.page <= 1} onClick={() => onPageChange(data.page - 1)}>
            Previous
          </Button>
          <span>
            Page {data.page} of {data.totalPages}
          </span>
          <Button
            disabled={data.page >= data.totalPages}
            onClick={() => onPageChange(data.page + 1)}
          >
            Next
          </Button>
        </nav>
      )}
    </>
  )
}

type DocumentActionsProps = {
  document: DocumentResponse
  formState: DocumentFormState
  deleteState: DeleteState
  onAskDelete: (id: string) => void
  onCancelDelete: () => void
  onConfirmDelete: (document: DocumentResponse) => void
}

// The bottom of a card: "Edit" and "Delete", or the delete question.
function DocumentActions({
  document,
  formState,
  deleteState,
  onAskDelete,
  onCancelDelete,
  onConfirmDelete,
}: DocumentActionsProps) {
  const isDeleting = deleteState.deletingId === document.id

  if (deleteState.confirmingId === document.id) {
    return (
      // role="group" + aria-label: a screen reader reads the question with its buttons.
      <span className="documents-confirm" role="group" aria-label={`Delete ${document.name}?`}>
        <span>Delete this document?</span>
        <Button
          variant="danger"
          disabled={isDeleting}
          ariaLabel={`Yes, delete ${document.name}`}
          onClick={() => onConfirmDelete(document)}
        >
          {isDeleting ? 'Deleting...' : 'Delete'}
        </Button>
        {/* autoFocus: the keyboard focus moves here, the safe choice, when the question opens. */}
        <Button disabled={isDeleting} autoFocus onClick={onCancelDelete}>
          Cancel
        </Button>
      </span>
    )
  }

  return (
    <>
      {/* aria-label: a screen reader says "Edit Passport", not only "Edit". */}
      <Link
        to={`/documents/${document.id}/edit`}
        state={formState}
        aria-label={`Edit ${document.name}`}
      >
        Edit
      </Link>
      {/* While another document is being deleted, the other Delete buttons wait. */}
      <button
        type="button"
        className="documents-delete"
        aria-label={`Delete ${document.name}`}
        disabled={deleteState.deletingId !== null}
        onClick={() => onAskDelete(document.id)}
      >
        Delete
      </button>
    </>
  )
}

export default DocumentsPage
