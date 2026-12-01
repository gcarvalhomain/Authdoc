import { useEffect, useState } from 'react'
import type { DocumentSummaryResponse } from '../../api/types.ts'
import { getDocumentSummary } from './api.ts'

export type SummaryState =
  | { status: 'loading' }
  | { status: 'loaded'; data: DocumentSummaryResponse }
  | { status: 'failed' }

// GET /api/documents/summary once, when the page opens. The Home page uses it
// twice (the welcome text and the "Needs attention" card), so it asks only once.
export function useDocumentSummary(): SummaryState {
  const [state, setState] = useState<SummaryState>({ status: 'loading' })

  useEffect(() => {
    // The user can leave the page before the answer arrives.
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

  return state
}
