import type { UserResponse } from '../api/types.ts'

// Decides between "Welcome" and "Welcome back" on the Home page.
//
// The API does not tell when the user signed in before, so the page uses two signs:
// - the account was created before today: the person has been here on another day;
// - this browser already showed the Home page to this user (a mark in localStorage).
// "Welcome back" needs one of them. Without both, it is the first visit, and the
// page says only "Welcome". On a new computer, an old account still gets
// "Welcome back", because of the first sign.

// One mark per user, so two people who share a browser do not mix.
function homeSeenKey(userId: string): string {
  return `authdoc.homeSeen.${userId}`
}

function createdBeforeToday(user: UserResponse, now: Date): boolean {
  // Midnight of today on the user's own clock: "today" is the day the person sees.
  const startOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate())
  return new Date(user.createdAt) < startOfToday
}

function hasSeenHome(userId: string): boolean {
  try {
    return localStorage.getItem(homeSeenKey(userId)) !== null
  } catch {
    // The browser can block localStorage (for example, some private windows).
    return false
  }
}

export function isReturningUser(user: UserResponse, now: Date = new Date()): boolean {
  return createdBeforeToday(user, now) || hasSeenHome(user.id)
}

// Called after the Home page is shown, so the next visit says "Welcome back".
export function markHomeSeen(userId: string): void {
  try {
    localStorage.setItem(homeSeenKey(userId), '1')
  } catch {
    // Without localStorage the mark is lost; the account age still works from tomorrow.
  }
}
