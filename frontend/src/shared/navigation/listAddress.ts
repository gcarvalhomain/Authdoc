// Helpers for a paged list whose page number lives in the address, like
// /documents?page=2 and /admin/users?page=2.

// Reads the page number from the address (?page=2).
// A missing or wrong value ("abc", "0", "-1", "2.5") means page 1.
export function readPage(value: string | null): number {
  const page = Number(value)
  return Number.isInteger(page) && page >= 1 ? page : 1
}

// What a form or an action sends back to a list: the success message to show.
export type ListMessageState = { message: string }

export function readMessage(state: unknown): string | null {
  const message = (state as Partial<ListMessageState> | null)?.message
  return typeof message === 'string' ? message : null
}
