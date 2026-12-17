import { authRequest } from '../../api/session.ts'
import type {
  DocumentRequest,
  DocumentResponse,
  DocumentStatus,
  DocumentSummaryResponse,
  DocumentTypesResponse,
  PagedResponse,
} from '../../api/types.ts'
import type { DocumentSort } from './documentHelpers.ts'

// One function per call of /api/documents, like features/auth/api.ts does for /api/auth.
// Every route here needs a signed-in user, so all of them use authRequest.

// How many documents the list page shows at a time.
export const documentsPageSize = 10

// The statuses of the "Needs attention" view of the list.
export const attentionStatuses: DocumentStatus[] = ['Expired', 'ExpiringSoon']

export type ListDocumentsOptions = {
  page: number
  pageSize: number
  // Only the documents with one of these statuses. Empty means all of them.
  statuses?: DocumentStatus[]
  // Text to find in the name, the number or the description. Empty means no search.
  search?: string
  // Null means the default order of the API: the oldest first, or the earliest
  // expiry date first when there are statuses.
  sort?: DocumentSort | null
}

// One page of the documents of the signed-in user.
export function listDocuments({
  page,
  pageSize,
  statuses = [],
  search = '',
  sort = null,
}: ListDocumentsOptions): Promise<PagedResponse<DocumentResponse>> {
  // URLSearchParams builds "page=2&pageSize=10" and escapes the values.
  const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
  // The API reads a repeated value as a list: "status=Expired&status=ExpiringSoon".
  for (const status of statuses) {
    query.append('status', status)
  }
  if (search) {
    query.set('search', search)
  }
  if (sort) {
    query.set('sort', sort)
  }
  return authRequest<PagedResponse<DocumentResponse>>(`/documents?${query}`)
}

// How many documents are in each status, and the ones that need attention first.
// The route is a literal segment, so the API does not read "summary" as an id.
export function getDocumentSummary(): Promise<DocumentSummaryResponse> {
  return authRequest<DocumentSummaryResponse>('/documents/summary')
}

// One document. The API answers 404 DOCUMENT_NOT_FOUND for a document
// of another user, so nobody can find out that it exists.
export function getDocument(id: string): Promise<DocumentResponse> {
  // encodeURIComponent: the id comes from the address, so it is escaped
  // before it goes into the path.
  return authRequest<DocumentResponse>(`/documents/${encodeURIComponent(id)}`)
}

// The countries and their document types, with the number rule of each type.
// The route is /api/document-types (not /api/documents/types), because
// /api/documents/{id} would read "types" as an id.
export function getDocumentTypes(): Promise<DocumentTypesResponse> {
  return authRequest<DocumentTypesResponse>('/document-types')
}

// Saves a new document and returns it (201 Created).
export function createDocument(request: DocumentRequest): Promise<DocumentResponse> {
  return authRequest<DocumentResponse>('/documents', { method: 'POST', body: request })
}

// Deletes a document. The API answers 204 No Content, so there is nothing to return.
export function deleteDocument(id: string): Promise<void> {
  return authRequest<void>(`/documents/${encodeURIComponent(id)}`, { method: 'DELETE' })
}

// Replaces all the fields of a document and returns it.
export function updateDocument(id: string, request: DocumentRequest): Promise<DocumentResponse> {
  return authRequest<DocumentResponse>(`/documents/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: request,
  })
}

// ---------- The file of a document ----------

// Sends the file and returns the document with its new file data.
// A new upload replaces the old file.
export function uploadDocumentFile(id: string, file: File): Promise<DocumentResponse> {
  // FormData builds a multipart/form-data body, like an HTML form with
  // <input type="file" name="file">. The API reads the part named "file".
  const body = new FormData()
  body.append('file', file)
  return authRequest<DocumentResponse>(`/documents/${encodeURIComponent(id)}/file`, {
    method: 'PUT',
    body,
  })
}

// The bytes of the file. A plain link cannot send the token, so the page
// downloads it with fetch and shows it from memory (see DocumentFileArea).
export function downloadDocumentFile(id: string): Promise<Blob> {
  return authRequest<Blob>(`/documents/${encodeURIComponent(id)}/file`, { responseType: 'blob' })
}

// Removes the file; the document stays. The API answers 204 No Content.
export function deleteDocumentFile(id: string): Promise<void> {
  return authRequest<void>(`/documents/${encodeURIComponent(id)}/file`, { method: 'DELETE' })
}
