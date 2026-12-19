import type { UserRole } from '../../api/types.ts'

// Small rules of the admin pages, without React, so Vitest can test them.

// The role that the role button gives: an admin becomes a user, a user an admin.
export function otherRole(role: UserRole): UserRole {
  return role === 'Admin' ? 'User' : 'Admin'
}

// The text of the role button of a user with this role.
export function roleActionLabel(role: UserRole): string {
  return role === 'Admin' ? 'Make user' : 'Make admin'
}

// The success message after a role change.
export function roleChangedMessage(name: string, newRole: UserRole): string {
  return newRole === 'Admin' ? `${name} is now an admin.` : `${name} is now a user.`
}

// The page to show after a delete. The last user of a page leaves that page
// empty, so the list shows the page before it. Page 1 stays page 1.
export function pageAfterDelete(page: number, itemsOnPage: number): number {
  return itemsOnPage === 1 && page > 1 ? page - 1 : page
}
