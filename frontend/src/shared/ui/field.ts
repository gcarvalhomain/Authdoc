// Shared by the form fields (Input, Select).

// The ids of the texts under a field: the help text and the error.
// aria-describedby links them to the field, so a screen reader reads them
// after the label. With no text at all, the attribute is left out.
export function fieldDescribedBy(name: string, hint?: string, error?: string): string | undefined {
  const ids = [hint ? `${name}-hint` : null, error ? `${name}-error` : null].filter(Boolean)
  return ids.length > 0 ? ids.join(' ') : undefined
}
