import { useEffect, useState } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router'
import { getDocument, updateDocument } from './api.ts'
import { documentNotFound, getErrorMessage } from '../../shared/errors/errorMessages.ts'
import type { DocumentFile, DocumentRequest, DocumentResponse } from '../../api/types.ts'
import Alert from '../../shared/ui/Alert.tsx'
import PageLayout from '../../shared/ui/PageLayout.tsx'
import { usePageTitle } from '../../shared/ui/usePageTitle.ts'
import DocumentFileArea from './DocumentFileArea.tsx'
import DocumentForm from './DocumentForm.tsx'
import {
  readReturnTo,
  toFormValues,
  type DocumentsListState,
} from './documentHelpers.ts'

// The ids of the API are GUIDs, like "93e4bd7d-b7be-4fc5-b7f7-18965492d52d".
// For any other text the API answers INVALID_REQUEST, so the page does not ask.
const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

// The answer of the request that loads the document, with the id it belongs to.
type LoadResult =
  | { id: string; status: 'loaded'; document: DocumentResponse }
  | { id: string; status: 'error'; message: string }

function EditDocumentPage() {
  usePageTitle('Edit document')
  // useParams reads the parts of the address: for /documents/123/edit, id is "123".
  // The route always has an id, so "?? ''" only satisfies TypeScript.
  const id = useParams().id ?? ''
  const navigate = useNavigate()
  const location = useLocation()
  const returnTo = readReturnTo(location.state)

  const isValidId = guidPattern.test(id)
  const [result, setResult] = useState<LoadResult | null>(null)

  useEffect(() => {
    if (!isValidId) {
      return
    }

    // If the id changes before the answer arrives, ignore the old answer.
    let ignore = false
    getDocument(id)
      .then((document) => {
        if (!ignore) {
          setResult({ id, status: 'loaded', document })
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

  async function handleSave(request: DocumentRequest) {
    // If this call fails, the error goes back to the form.
    await updateDocument(id, request)
    const state: DocumentsListState = { message: 'Document updated.' }
    navigate(returnTo, { state })
  }

  // The file area saves at once, so the page keeps the new file data in the loaded
  // document. The form keeps its own values, so text the user typed is not lost.
  function handleFileChange(file: DocumentFile | null) {
    setResult((current) =>
      current?.status === 'loaded' ? { ...current, document: { ...current.document, file } } : current,
    )
  }

  // A wrong id gets the same message as a document that does not exist.
  const current: LoadResult | null = !isValidId
    ? { id, status: 'error', message: documentNotFound }
    : result?.id === id
      ? result
      : null

  return (
    <PageLayout>
      <h1>Edit document</h1>

      {!current && <p>Loading document...</p>}

      {current?.status === 'error' && (
        <>
          <Alert variant="error">{current.message}</Alert>
          <p>
            <Link to={returnTo}>Back to my documents</Link>
          </p>
        </>
      )}

      {current?.status === 'loaded' && (
        <div className="document-form-card">
          {/* key: a new document gets a new form, with its own values. */}
          <DocumentForm
            key={current.document.id}
            initialValues={toFormValues(current.document)}
            submitLabel="Save changes"
            submittingLabel="Saving..."
            onSave={handleSave}
            onCancel={() => navigate(returnTo)}
          />
        </div>
      )}

      {current?.status === 'loaded' && (
        <div className="document-form-card">
          <DocumentFileArea
            documentId={current.document.id}
            documentName={current.document.name}
            file={current.document.file}
            onFileChange={handleFileChange}
          />
        </div>
      )}
    </PageLayout>
  )
}

export default EditDocumentPage
