import { ApiError } from '../../api/client.ts'

export const sessionEnded ='Your session has ended. Please sign in again.'
// The API gives the same answer for a deleted document and for a document
// of another user, so the text does not say which one it is.
export const documentNotFound = 'This document does not exist or was deleted.'
const somethingWentWrong ='Something went wrong. Please try again.'

// Texts for the error codes where the API message is too technical for a user.
// Every other code shows the message that the API sent, for example
// "Email is already in use".
const messages: Record<string, string> = {
  UNAUTHORIZED: sessionEnded,
  INVALID_REFRESH_TOKEN: sessionEnded,
  TOO_MANY_REQUESTS: 'Too many attempts. Please wait a moment and try again.',
  INTERNAL_ERROR: somethingWentWrong,
  NETWORK_ERROR: 'Could not reach the server. Check your connection and try again.',
  UNKNOWN_ERROR: somethingWentWrong,
  DOCUMENT_NOT_FOUND: documentNotFound,
}

// Returns the text to show to the user for an error that a page caught.
export function getErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    // Object.hasOwn ignores names that every object has, like "toString":
    // messages["toString"] would return a function, not a text.
    return Object.hasOwn(messages, error.code) ? messages[error.code] : error.message
  }

  // Not an error from apiRequest, so it is a mistake in the frontend code.
  return somethingWentWrong
}
