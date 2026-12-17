import type {
  CountryOption,
  DocumentRequest,
  DocumentResponse,
  DocumentStatus,
  DocumentTypeOption,
} from '../../api/types.ts'

// ---------- The values of the document form ----------

// The size limits of the API (the constants in Authdoc/Src/Models/Entities/Document.cs).
// The form uses them so the user cannot type more. The API still checks them:
// the browser limit is only a help, anyone can call the API without this page.
export const documentLimits = {
  name: 100,
  number: 50,
  description: 500,
}

// What the form fields hold. Every field of a form is text, also the dates
// ("2026-11-22", or "" when the field is empty), so the form keeps strings
// here and turns them into a DocumentRequest only when it saves.
export type DocumentFormValues = {
  // BR, PT or ES, or "" before the user chooses.
  country: string
  // A type code of that country, like "CPF", or "" before the user chooses.
  type: string
  name: string
  number: string
  description: string
  issuedAt: string
  expiresAt: string
}

export const emptyDocumentValues: DocumentFormValues = {
  country: '',
  type: '',
  name: '',
  number: '',
  description: '',
  issuedAt: '',
  expiresAt: '',
}

// The values of an existing document, to fill in the edit form.
// A date field and the API use the same format ("2026-11-22"), so the dates
// go into the fields as they are, with no time zone problem.
export function toFormValues(document: DocumentResponse): DocumentFormValues {
  return {
    country: document.country,
    type: document.type,
    name: document.name,
    number: document.number,
    description: document.description ?? '',
    issuedAt: document.issuedAt,
    expiresAt: document.expiresAt ?? '',
  }
}

// The body that the API expects. The API trims the texts itself.
export function toDocumentRequest(values: DocumentFormValues): DocumentRequest {
  return {
    country: values.country,
    type: values.type,
    name: values.name,
    number: values.number,
    // An empty description is "no description".
    description: values.description.trim() === '' ? null : values.description,
    // An empty issue date is left out (undefined is not written to the JSON),
    // so the API answers ISSUED_AT_REQUIRED.
    issuedAt: values.issuedAt === '' ? undefined : values.issuedAt,
    // An empty expiry date means "it does not expire".
    expiresAt: values.expiresAt === '' ? null : values.expiresAt,
  }
}

// ---------- The number rule of each type ----------

// The characters people type to format a number, like "123.456.789-09".
// The same list as Authdoc/Src/Validators/DocumentNumber.cs.
// The dash is last in the brackets, so it means a dash and not a range.
const numberSeparators = /[ ./-]/g

// The same steps as the API: OTHER is only trimmed; any other type loses its
// separators and gets upper case letters ("fz 123.456" becomes "FZ123456").
export function normalizeDocumentNumber(typeCode: string, number: string): string {
  if (typeCode === 'OTHER') {
    return number.trim()
  }

  return number.replace(numberSeparators, '').toUpperCase()
}

// True when the number fits the pattern of the type, after the normalization.
// A type with no pattern (OTHER) accepts any text, and an empty number is left
// to the API, which answers NUMBER_REQUIRED.
export function numberMatchesType(type: DocumentTypeOption, number: string): boolean {
  const normalized = normalizeDocumentNumber(type.code, number)
  if (type.pattern === null || normalized === '') {
    return true
  }

  return new RegExp(type.pattern).test(normalized)
}

// The help text under the Number field, like "11 digits · Example: 12345678909".
export function numberHint(type: DocumentTypeOption): string {
  return type.example ? `${type.format} · Example: ${type.example}` : type.format
}

// ---------- How the list shows a document ----------

export type StatusBadge = {
  label: string
  variant: 'success' | 'warning' | 'danger' | 'neutral'
}

// The badge of each status: green, amber or red. A value that this frontend does
// not know yet (a newer API) shows as it came, in grey, instead of breaking the page.
export function statusBadge(status: DocumentStatus): StatusBadge {
  switch (status) {
    case 'Valid':
      return { label: 'Valid', variant: 'success' }
    case 'ExpiringSoon':
      return { label: 'Expiring soon', variant: 'warning' }
    case 'Expired':
      return { label: 'Expired', variant: 'danger' }
    default:
      return { label: String(status), variant: 'neutral' }
  }
}

// The day text of a document that needs attention, from daysLeft of the API:
// "Expires today", "Expires in 9 days", "Expired 10 days ago".
export function daysLeftText(daysLeft: number): string {
  if (daysLeft === 0) {
    return 'Expires today'
  }
  if (daysLeft > 0) {
    return `Expires in ${daysLeft} ${daysLeft === 1 ? 'day' : 'days'}`
  }
  const daysAgo = -daysLeft
  return `Expired ${daysAgo} ${daysAgo === 1 ? 'day' : 'days'} ago`
}

// The counts of the notice, like "1 expired and 2 expiring soon.".
// A count of zero is left out. Empty when nothing needs attention.
export function attentionCountsText(expired: number, expiringSoon: number): string {
  const parts: string[] = []
  if (expired > 0) {
    parts.push(`${expired} expired`)
  }
  if (expiringSoon > 0) {
    parts.push(`${expiringSoon} expiring soon`)
  }
  return parts.length === 0 ? '' : `${parts.join(' and ')}.`
}

// The country name and the type label of a document, from GET /api/document-types.
// Without the list (still loading, or the call failed) the codes are shown instead.
export function describeDocument(
  document: DocumentResponse,
  countries: CountryOption[] | null,
): { countryName: string; typeLabel: string } {
  const country = countries?.find((option) => option.code === document.country)
  const type = country?.types.find((option) => option.code === document.type)
  return { countryName: country?.name ?? document.country, typeLabel: type?.label ?? document.type }
}

// ---------- The file of a document ----------

// The upload limits of the API (see "Document files" in docs/api.md).
export const fileLimits = {
  maxBytes: 10 * 1024 * 1024,
  // For <input accept>: the file picker shows these first.
  accept: '.pdf,.jpg,.jpeg,.png,application/pdf,image/jpeg,image/png',
}

const acceptedFileTypes = ['application/pdf', 'image/jpeg', 'image/png']

// The same checks as the API, before the upload, so the user does not wait for
// 10 MB to travel just to see an error. The browser guesses the type from the file
// name; the API looks at the first bytes of the file, so it still has the last word.
// Returns the text of the error, or null when the file can be sent.
export function checkFile(file: File): string | null {
  if (file.size === 0) {
    return 'The file is empty.'
  }
  if (file.size > fileLimits.maxBytes) {
    return 'File must have at most 10 MB'
  }
  if (!acceptedFileTypes.includes(file.type)) {
    return 'File must be a PDF, JPEG or PNG'
  }
  return null
}

// "482113" becomes "471 KB", like the sizes in a file explorer.
export function formatFileSize(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`
  }
  if (bytes < 1024 * 1024) {
    return `${Math.round(bytes / 1024)} KB`
  }
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

// ---------- Moving between the list and the form ----------
//
// React Router can send a hidden "state" with a navigation. It is not in the
// address, and it is kept in the browser history of that page.

// The "Needs attention" view of the list: only the expired and expiring soon documents.
// The filter lives in the address, like the page number.
export const attentionFilter = 'attention'
export const attentionListPath = `/documents?filter=${attentionFilter}`

// ---------- Search and order of the list ----------
//
// They live in the address too (?q=passport&sort=name), so a reload, the Back
// button and a shared link keep them.

// The orders that GET /api/documents knows (?sort=). Without one, the API uses its
// default: the oldest first, or the earliest expiry first in "Needs attention".
export type DocumentSort = 'created' | 'newest' | 'name' | 'expiry'

export const sortOptions: { value: DocumentSort; label: string }[] = [
  { value: 'created', label: 'Oldest first' },
  { value: 'newest', label: 'Newest first' },
  { value: 'name', label: 'Name (A to Z)' },
  { value: 'expiry', label: 'Expiry date' },
]

// The API answers 400 SEARCH_TOO_LONG above this.
export const searchMaxLength = 100

// Reads the search text from the address (?q=). Blank means no search.
export function readSearch(value: string | null): string {
  return (value ?? '').trim().slice(0, searchMaxLength)
}

// Reads the order from the address (?sort=). Anything the API does not know means
// the default order (null), so the API never gets a wrong value (400 SORT_INVALID).
export function readSort(value: string | null): DocumentSort | null {
  return sortOptions.find((option) => option.value === value)?.value ?? null
}

// What the list shows: the view, the search, the order and the page.
export type ListView = {
  page: number
  isAttention: boolean
  search: string
  sort: DocumentSort | null
}

// The address of a list view, without the defaults, so it stays clean:
// /documents, or /documents?q=passport&sort=name&page=2.
export function listParams({ page, isAttention, search, sort }: ListView): Record<string, string> {
  const params: Record<string, string> = {}
  if (isAttention) {
    params.filter = attentionFilter
  }
  if (search) {
    params.q = search
  }
  if (sort) {
    params.sort = sort
  }
  if (page !== 1) {
    params.page = String(page)
  }
  return params
}

// Reads the page number from the address (?page=2).
// A missing or wrong value ("abc", "0", "-1", "2.5") means page 1.
export function readPage(value: string | null): number {
  const page = Number(value)
  return Number.isInteger(page) && page >= 1 ? page : 1
}

// What the list sends to the form: the address of the list page to go back to.
export type DocumentFormState = { returnTo: string }

// What the form sends back to the list: the success message to show.
export type DocumentsListState = { message: string }

// Where the form goes after Save or Cancel. Only an address of the list is
// accepted, so a strange state cannot send the user to another place.
export function readReturnTo(state: unknown): string {
  const returnTo = (state as Partial<DocumentFormState> | null)?.returnTo
  return typeof returnTo === 'string' && returnTo.startsWith('/documents') ? returnTo : '/documents'
}

export function readMessage(state: unknown): string | null {
  const message = (state as Partial<DocumentsListState> | null)?.message
  return typeof message === 'string' ? message : null
}
