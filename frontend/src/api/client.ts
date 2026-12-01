import type { AccountLinkRequiredResponse } from './types.ts'

// The error that apiRequest throws when a call fails.
// A page catches it and reads `code` to decide what to show.
export class ApiError extends Error {
  status: number
  code: string
  // Only in a 409 ACCOUNT_LINK_REQUIRED of Sign in with Microsoft: the email of the
  // Authdoc account that must confirm its password once.
  email: string | null

  constructor(status: number, code: string, message: string, email: string | null = null) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.email = email
  }
}

export type RequestOptions = {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  // An object goes as JSON. A FormData (a file upload) goes as multipart/form-data.
  body?: unknown
  token?: string
  // 'json' (the default) reads the answer as JSON. 'blob' returns the raw
  // bytes, like a downloaded file; then T is Blob.
  responseType?: 'json' | 'blob'
}

// Calls the API and returns the JSON of the answer.
// T is the type of that answer, for example:
//   const login = await apiRequest<LoginResponse>('/auth/login', { method: 'POST', body })
export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { method = 'GET', body, token, responseType = 'json' } = options
  // A FormData is sent as it is, and the browser writes its own Content-Type
  // (multipart/form-data with the "boundary" that separates the parts).
  // Setting the header here would leave the boundary out, and the API could not read the file.
  const isFormData = body instanceof FormData

  const headers: Record<string, string> = {}
  if (body !== undefined && !isFormData) {
    headers['Content-Type'] = 'application/json'
  }
  if (token) {
    headers['Authorization'] = `Bearer ${token}`
  }

  let response: Response
  try {
    response = await fetch(`/api${path}`, {
      method,
      headers,
      body: body === undefined ? undefined : isFormData ? body : JSON.stringify(body),
    })
  } catch {
    // fetch fails like this only when no answer arrives at all (no network).
    throw new ApiError(0, 'NETWORK_ERROR', 'Could not reach the server')
  }

  if (!response.ok) {
    throw await readError(response)
  }

  // 204 No Content: the call worked and there is no body to read.
  if (response.status === 204) {
    return undefined as T
  }

  if (responseType === 'blob') {
    try {
      return (await response.blob()) as T
    } catch {
      // The connection dropped while the file arrived.
      throw new ApiError(response.status, 'NETWORK_ERROR', 'Could not reach the server')
    }
  }

  try {
    return (await readJson(response)) as T
  } catch (error) {
    if (error instanceof ApiError) {
      throw error
    }
    // A success answer from the API is always JSON. If it is not (for example, an
    // HTML page from a wrong proxy setting), the page gets an ApiError, like in
    // any other failure, and not a raw error from JSON parsing.
    throw new ApiError(response.status, 'UNKNOWN_ERROR', 'An unexpected error occurred')
  }
}

// Reads the body of an answer as JSON. The two ways it can fail are different:
// - the connection drops while the body arrives: fetch gives a TypeError, which
//   becomes NETWORK_ERROR here;
// - the body is not JSON: JSON parsing gives a SyntaxError, which goes to the caller.
async function readJson(response: Response): Promise<unknown> {
  try {
    return await response.json()
  } catch (error) {
    if (error instanceof TypeError) {
      throw new ApiError(response.status, 'NETWORK_ERROR', 'Could not reach the server')
    }
    throw error
  }
}

// Turns an error answer into an ApiError.
async function readError(response: Response): Promise<ApiError> {
  try {
    const error = (await readJson(response)) as Partial<AccountLinkRequiredResponse>
    if (typeof error.code === 'string' && typeof error.message === 'string') {
      const email = typeof error.email === 'string' ? error.email : null
      return new ApiError(response.status, error.code, error.message, email)
    }
  } catch (error) {
    if (error instanceof ApiError) {
      return error
    }
    // The body is not JSON. The rules below decide the code.
  }

  // The API always answers an error as { code, message }, so this answer did not
  // come from the API. 502, 503 and 504 mean that something in the middle (in
  // development, the Vite proxy) could not reach the API, for example because
  // the API is not running.
  // 413: the web server cut a body far above the upload limit before it reached
  // the API, so there is no JSON. The page checks the size first, so this is rare.
  if (response.status === 413) {
    return new ApiError(413, 'FILE_TOO_LARGE', 'File must have at most 10 MB')
  }

  if (response.status >= 502 && response.status <= 504) {
    return new ApiError(response.status, 'NETWORK_ERROR', 'Could not reach the server')
  }

  return new ApiError(response.status, 'UNKNOWN_ERROR', 'An unexpected error occurred')
}
