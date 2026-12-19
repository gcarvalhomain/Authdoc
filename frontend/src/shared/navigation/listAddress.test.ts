import { describe, expect, it } from 'vitest'
import { readMessage, readPage } from './listAddress.ts'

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

describe('readMessage', () => {
  it('reads the success message sent by the form', () => {
    expect(readMessage({ message: 'Document saved.' })).toBe('Document saved.')
  })

  it.each([null, {}, { message: 1 }])('returns null for the state %j', (state) => {
    expect(readMessage(state)).toBeNull()
  })
})
