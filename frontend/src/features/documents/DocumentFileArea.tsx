import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { ApiError } from '../../api/client.ts'
import type { DocumentFile } from '../../api/types.ts'
import { getErrorMessage } from '../../shared/errors/errorMessages.ts'
import Alert from '../../shared/ui/Alert.tsx'
import Button from '../../shared/ui/Button.tsx'
import Spinner from '../../shared/ui/Spinner.tsx'
import { deleteDocumentFile, downloadDocumentFile, uploadDocumentFile } from './api.ts'
import { checkFile, fileLimits, formatFileSize } from './documentHelpers.ts'
import './DocumentFileArea.css'

type DocumentFileAreaProps = {
  documentId: string
  // The name of the document, so a screen reader says "Download the file of My passport".
  documentName: string
  file: DocumentFile | null
  // The page keeps the document; this tells it the new file data (or null after a remove).
  onFileChange: (file: DocumentFile | null) => void
}

// What the area is doing now. Only one action runs at a time.
type Busy = 'uploading' | 'downloading' | 'printing' | 'removing' | null

// A blob address works only while the page keeps it. The print tab gets one minute
// to load the file; after that the memory is freed.
const printUrlLifetimeMs = 60_000

function formatUploadDate(value: string): string {
  return new Date(value).toLocaleDateString('en-US', { dateStyle: 'medium' })
}

// The file of a document: add, replace, download, print and remove it.
// Each action talks to the API at once; it is not part of the form's Save.
function DocumentFileArea({ documentId, documentName, file, onFileChange }: DocumentFileAreaProps) {
  const [busy, setBusy] = useState<Busy>(null)
  const [error, setError] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [isConfirmingRemove, setIsConfirmingRemove] = useState(false)

  // The <input type="file"> is hidden; the buttons open it with a click in code.
  // useRef keeps a reference to the element, like a field that points to a control.
  const fileInput = useRef<HTMLInputElement>(null)

  // False after the user leaves the page: a late answer must not change its state.
  const isMounted = useRef(true)
  useEffect(() => {
    isMounted.current = true
    return () => {
      isMounted.current = false
    }
  }, [])

  function startAction(action: Busy) {
    setBusy(action)
    setError(null)
    setMessage(null)
  }

  function chooseFile() {
    fileInput.current?.click()
  }

  async function handleFileChosen(event: ChangeEvent<HTMLInputElement>) {
    const chosen = event.target.files?.[0]
    // Clearing the input lets the user choose the same file again after an error.
    event.target.value = ''
    if (!chosen) {
      return
    }

    const problem = checkFile(chosen)
    if (problem) {
      setMessage(null)
      setError(problem)
      return
    }

    const hadFile = file !== null
    startAction('uploading')
    try {
      const updated = await uploadDocumentFile(documentId, chosen)
      if (isMounted.current) {
        onFileChange(updated.file)
        setMessage(hadFile ? 'File replaced.' : 'File added.')
      }
    } catch (caught) {
      if (isMounted.current) {
        setError(getErrorMessage(caught))
      }
    } finally {
      if (isMounted.current) {
        setBusy(null)
      }
    }
  }

  async function handleDownload(fileName: string) {
    startAction('downloading')
    try {
      const blob = await downloadDocumentFile(documentId)
      // A temporary address for the bytes in memory, and a link with "download"
      // and the file name. A click on it saves the file, like any download.
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = fileName
      document.body.append(link)
      link.click()
      link.remove()
      // The browser has started the download by now; free the memory soon after.
      setTimeout(() => URL.revokeObjectURL(url), 1000)
    } catch (caught) {
      if (isMounted.current) {
        setError(getErrorMessage(caught))
      }
    } finally {
      if (isMounted.current) {
        setBusy(null)
      }
    }
  }

  async function handlePrint() {
    // The new tab opens now, during the click. A browser blocks a tab that a page
    // opens later (after an await), because it looks like a pop-up.
    const printTab = window.open('', '_blank')
    if (!printTab) {
      setMessage(null)
      setError('Your browser blocked the new tab. Allow pop-ups for this site and try again.')
      return
    }
    // The new tab must not control this page.
    printTab.opener = null
    printTab.document.title = 'Loading the file...'

    startAction('printing')
    try {
      const blob = await downloadDocumentFile(documentId)
      const url = URL.createObjectURL(blob)
      // The browser shows the PDF or the image with its own Print button.
      printTab.location.href = url
      setTimeout(() => URL.revokeObjectURL(url), printUrlLifetimeMs)
    } catch (caught) {
      printTab.close()
      if (isMounted.current) {
        setError(getErrorMessage(caught))
      }
    } finally {
      if (isMounted.current) {
        setBusy(null)
      }
    }
  }

  async function handleRemove() {
    startAction('removing')
    try {
      await deleteDocumentFile(documentId)
    } catch (caught) {
      // Already removed (for example, in another tab): the goal is reached.
      if (!(caught instanceof ApiError) || caught.code !== 'FILE_NOT_FOUND') {
        if (isMounted.current) {
          setError(getErrorMessage(caught))
          setBusy(null)
          setIsConfirmingRemove(false)
        }
        return
      }
    }

    if (isMounted.current) {
      onFileChange(null)
      setMessage('File removed.')
      setBusy(null)
      setIsConfirmingRemove(false)
    }
  }

  const isBusy = busy !== null

  return (
    <section className="file-area" aria-labelledby="file-area-title">
      <h2 id="file-area-title" className="file-area-title">
        File
      </h2>
      <p className="file-area-intro">
        A copy of the document (PDF, JPEG or PNG, up to 10 MB), to download or print if you lose
        the original.
      </p>

      {message && <Alert variant="success">{message}</Alert>}
      {error && <Alert variant="error">{error}</Alert>}

      {file ? (
        <div className="file-area-file">
          <p className="file-area-name">{file.fileName}</p>
          <p className="file-area-details">
            {formatFileSize(file.sizeBytes)} · Added on {formatUploadDate(file.uploadedAt)}
          </p>
        </div>
      ) : (
        <p className="file-area-empty">No file yet.</p>
      )}

      {busy === 'uploading' && <Spinner label="Uploading..." />}

      {file && isConfirmingRemove ? (
        // role="group" + aria-label: a screen reader reads the question with its buttons.
        <div className="file-area-actions" role="group" aria-label="Remove the file?">
          <span>Remove this file? The document stays.</span>
          <Button variant="danger" disabled={isBusy} onClick={handleRemove}>
            {busy === 'removing' ? 'Removing...' : 'Remove'}
          </Button>
          {/* autoFocus: the safe choice gets the keyboard focus when the question opens. */}
          <Button disabled={isBusy} autoFocus onClick={() => setIsConfirmingRemove(false)}>
            Cancel
          </Button>
        </div>
      ) : file ? (
        <div className="file-area-actions">
          <Button
            variant="primary"
            disabled={isBusy}
            ariaLabel={`Download the file of ${documentName}`}
            onClick={() => handleDownload(file.fileName)}
          >
            {busy === 'downloading' ? 'Downloading...' : 'Download'}
          </Button>
          <Button disabled={isBusy} ariaLabel={`Print the file of ${documentName}`} onClick={handlePrint}>
            {busy === 'printing' ? 'Opening...' : 'Print'}
          </Button>
          <Button disabled={isBusy} onClick={chooseFile}>
            Replace file
          </Button>
          <Button
            variant="danger"
            disabled={isBusy}
            onClick={() => {
              setError(null)
              setMessage(null)
              setIsConfirmingRemove(true)
            }}
          >
            Remove file
          </Button>
        </div>
      ) : (
        <div className="file-area-actions">
          <Button variant="primary" disabled={isBusy} onClick={chooseFile}>
            Add file
          </Button>
        </div>
      )}

      {/* The real file picker. It is hidden because its look cannot be styled;
          the buttons above open it. */}
      <input
        ref={fileInput}
        type="file"
        accept={fileLimits.accept}
        hidden
        onChange={handleFileChosen}
      />
    </section>
  )
}

export default DocumentFileArea
