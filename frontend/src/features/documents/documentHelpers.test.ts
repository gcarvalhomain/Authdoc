import { describe, expect, it } from 'vitest'
import type { DocumentStatus, DocumentTypeOption } from '../../api/types.ts'
import {
  attentionCountsText,
  checkFile,
  daysLeftText,
  emptyDocumentValues,
  formatFileSize,
  listParams,
  normalizeDocumentNumber,
  numberHint,
  numberMatchesType,
  readMessage,
  readPage,
  readReturnTo,
  readSearch,
  readSort,
  sortOptions,
  statusBadge,
  toDocumentRequest,
} from './documentHelpers.ts'

// A type with a number rule, like the CPF of Brazil.
const cpf: DocumentTypeOption = {
  code: 'CPF',
  label: 'CPF',
  pattern: '^\\d{11}$',
  format: '11 digits',
  example: '12345678909',
}

// The type with no rule: any text is a valid number.
const other: DocumentTypeOption = {
  code: 'OTHER',
  label: 'Other',
  pattern: null,
  format: 'Any text',
  example: null,
}

// A file with the given size and type. Only the size is faked, so the test
// does not need to build 10 MB of real content.
function fakeFile(size: number, type: string): File {
  const file = new File([], 'document', { type })
  Object.defineProperty(file, 'size', { value: size })
  return file
}

describe('readPage', () => {
  it.each([
    ['2', 2],
    ['10', 10],
  ])('reads %s as page %i', (value, expected) => {
    expect(readPage(value)).toBe(expected)
  })

  it.each([null, '', 'abc', '0', '-1', '2.5'])('turns %j into page 1', (value) => {
    expect(readPage(value)).toBe(1)
  })
})

describe('readSearch', () => {
  it('trims the text of ?q=', () => {
    expect(readSearch('  passport ')).toBe('passport')
  })

  it.each([null, '', '   '])('turns %j into no search', (value) => {
    expect(readSearch(value)).toBe('')
  })

  it('keeps at most 100 characters, the limit of the API', () => {
    expect(readSearch('a'.repeat(150))).toHaveLength(100)
  })
})

describe('readSort', () => {
  it.each(['created', 'newest', 'name', 'expiry'])('accepts %s', (value) => {
    expect(readSort(value)).toBe(value)
  })

  it.each([null, '', 'oldest', 'NAME', 'name;'])('turns %j into the default order', (value) => {
    expect(readSort(value)).toBeNull()
  })

  it('has a label for every order the API knows', () => {
    expect(sortOptions.map((option) => option.value)).toEqual(['created', 'newest', 'name', 'expiry'])
  })
})

describe('listParams', () => {
  it('leaves out every default, so the address stays /documents', () => {
    expect(listParams({ page: 1, isAttention: false, search: '', sort: null })).toEqual({})
  })

  it('keeps the view, the search, the order and the page', () => {
    expect(listParams({ page: 2, isAttention: true, search: 'passport', sort: 'name' })).toEqual({
      filter: 'attention',
      q: 'passport',
      sort: 'name',
      page: '2',
    })
  })
})

describe('normalizeDocumentNumber', () => {
  it('removes the separators of a typed number', () => {
    expect(normalizeDocumentNumber('CPF', '123.456.789-09')).toBe('12345678909')
  })

  it('removes spaces and slashes and turns letters to upper case', () => {
    expect(normalizeDocumentNumber('PASSPORT', 'fz 123/456')).toBe('FZ123456')
  })

  it('only trims a number of type OTHER', () => {
    expect(normalizeDocumentNumber('OTHER', '  ab-12.3  ')).toBe('ab-12.3')
  })
})

describe('numberMatchesType', () => {
  it('accepts a number that fits the pattern after the normalization', () => {
    expect(numberMatchesType(cpf, '123.456.789-09')).toBe(true)
  })

  it('rejects a number that does not fit the pattern', () => {
    expect(numberMatchesType(cpf, '1234')).toBe(false)
  })

  it('leaves an empty number to the API', () => {
    expect(numberMatchesType(cpf, ' . - ')).toBe(true)
  })

  it('accepts any text for a type with no pattern', () => {
    expect(numberMatchesType(other, 'anything at all')).toBe(true)
  })
})

describe('numberHint', () => {
  it('shows the format and the example', () => {
    expect(numberHint(cpf)).toBe('11 digits · Example: 12345678909')
  })

  it('shows only the format when there is no example', () => {
    expect(numberHint(other)).toBe('Any text')
  })
})

describe('toDocumentRequest', () => {
  it('turns the empty optional fields into null and leaves out an empty issue date', () => {
    const request = toDocumentRequest({ ...emptyDocumentValues, description: '   ' })

    expect(request.description).toBeNull()
    expect(request.expiresAt).toBeNull()
    expect(JSON.parse(JSON.stringify(request))).not.toHaveProperty('issuedAt')
  })

  it('keeps the filled fields as they are', () => {
    const values = {
      country: 'BR',
      type: 'CPF',
      name: 'My CPF',
      number: '123.456.789-09',
      description: 'Card in the wallet',
      issuedAt: '2020-01-15',
      expiresAt: '2030-01-15',
    }

    expect(toDocumentRequest(values)).toEqual(values)
  })
})

describe('statusBadge', () => {
  it.each([
    ['Valid', 'Valid', 'success'],
    ['ExpiringSoon', 'Expiring soon', 'warning'],
    ['Expired', 'Expired', 'danger'],
  ] as const)('shows %s as "%s" in %s', (status, label, variant) => {
    expect(statusBadge(status)).toEqual({ label, variant })
  })

  it('shows a status it does not know as it came, in grey', () => {
    // A newer API could send a status that this frontend does not know yet.
    const unknown = 'Archived' as DocumentStatus

    expect(statusBadge(unknown)).toEqual({ label: 'Archived', variant: 'neutral' })
  })
})

describe('daysLeftText', () => {
  it.each([
    [0, 'Expires today'],
    [1, 'Expires in 1 day'],
    [9, 'Expires in 9 days'],
    [-1, 'Expired 1 day ago'],
    [-10, 'Expired 10 days ago'],
  ])('writes %i days as "%s"', (daysLeft, expected) => {
    expect(daysLeftText(daysLeft)).toBe(expected)
  })
})

describe('attentionCountsText', () => {
  it.each([
    [1, 2, '1 expired and 2 expiring soon.'],
    [3, 0, '3 expired.'],
    [0, 1, '1 expiring soon.'],
    [0, 0, ''],
  ])('writes %i expired and %i expiring soon as "%s"', (expired, expiringSoon, expected) => {
    expect(attentionCountsText(expired, expiringSoon)).toBe(expected)
  })
})

describe('checkFile', () => {
  it.each(['application/pdf', 'image/jpeg', 'image/png'])('accepts a file of type %s', (type) => {
    expect(checkFile(fakeFile(1024, type))).toBeNull()
  })

  it('accepts a file of exactly 10 MB', () => {
    expect(checkFile(fakeFile(10 * 1024 * 1024, 'application/pdf'))).toBeNull()
  })

  it('rejects an empty file', () => {
    expect(checkFile(fakeFile(0, 'application/pdf'))).toBe('The file is empty.')
  })

  it('rejects a file bigger than 10 MB', () => {
    expect(checkFile(fakeFile(10 * 1024 * 1024 + 1, 'application/pdf'))).toBe(
      'File must have at most 10 MB',
    )
  })

  it('rejects a file of another type', () => {
    expect(checkFile(fakeFile(1024, 'text/plain'))).toBe('File must be a PDF, JPEG or PNG')
  })
})

describe('formatFileSize', () => {
  it.each([
    [0, '0 B'],
    [1023, '1023 B'],
    [482113, '471 KB'],
    [5 * 1024 * 1024, '5.0 MB'],
  ])('writes %i bytes as "%s"', (bytes, expected) => {
    expect(formatFileSize(bytes)).toBe(expected)
  })
})

describe('readReturnTo', () => {
  it('keeps an address of the list', () => {
    expect(readReturnTo({ returnTo: '/documents?page=2' })).toBe('/documents?page=2')
  })

  it.each([
    null,
    undefined,
    {},
    { returnTo: 42 },
    { returnTo: '/account' },
    { returnTo: 'https://example.com' },
  ])('goes to the list for the state %j', (state) => {
    expect(readReturnTo(state)).toBe('/documents')
  })
})

describe('readMessage', () => {
  it('reads the success message sent by the form', () => {
    expect(readMessage({ message: 'Document saved.' })).toBe('Document saved.')
  })

  it.each([null, {}, { message: 1 }])('returns null for the state %j', (state) => {
    expect(readMessage(state)).toBeNull()
  })
})
