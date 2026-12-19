import { describe, expect, it } from 'vitest'
import {
  otherRole,
  pageAfterDelete,
  roleActionLabel,
  roleChangedMessage,
} from './adminHelpers.ts'

describe('otherRole', () => {
  it('turns an admin into a user and a user into an admin', () => {
    expect(otherRole('Admin')).toBe('User')
    expect(otherRole('User')).toBe('Admin')
  })
})

describe('roleActionLabel', () => {
  it('names the role the button gives', () => {
    expect(roleActionLabel('User')).toBe('Make admin')
    expect(roleActionLabel('Admin')).toBe('Make user')
  })
})

describe('roleChangedMessage', () => {
  it('says the new role of the user', () => {
    expect(roleChangedMessage('Ana', 'Admin')).toBe('Ana is now an admin.')
    expect(roleChangedMessage('Ana', 'User')).toBe('Ana is now a user.')
  })
})

describe('pageAfterDelete', () => {
  it('opens the page before when the last user of a page is deleted', () => {
    expect(pageAfterDelete(3, 1)).toBe(2)
  })

  it('stays on the same page when other users are left on it', () => {
    expect(pageAfterDelete(3, 4)).toBe(3)
  })

  it('stays on page 1', () => {
    expect(pageAfterDelete(1, 1)).toBe(1)
  })
})
