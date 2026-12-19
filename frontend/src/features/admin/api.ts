import { authRequest } from '../../api/session.ts'
import type {
  PagedResponse,
  UpdateUserRequest,
  UpdateUserRoleRequest,
  UserResponse,
  UserRole,
} from '../../api/types.ts'

// One function per call of /api/users. Every route here needs the Admin role:
// the API answers 403 to anybody else, whatever the app shows.

// How many users the list page shows at a time.
export const usersPageSize = 10

// One page of all the users, the oldest account first.
export function listUsers(page: number): Promise<PagedResponse<UserResponse>> {
  const query = new URLSearchParams({ page: String(page), pageSize: String(usersPageSize) })
  return authRequest<PagedResponse<UserResponse>>(`/users?${query}`)
}

// One user. 404 USER_NOT_FOUND when it does not exist (or was deleted).
export function getUser(id: string): Promise<UserResponse> {
  return authRequest<UserResponse>(`/users/${encodeURIComponent(id)}`)
}

// Changes the name and the email. The role has its own route below.
export function updateUser(id: string, request: UpdateUserRequest): Promise<UserResponse> {
  return authRequest<UserResponse>(`/users/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: request,
  })
}

// The only way to change a role. The API refuses the admin's own role
// (CANNOT_CHANGE_OWN_ROLE) and the last admin (LAST_ADMIN).
export function changeUserRole(id: string, role: UserRole): Promise<UserResponse> {
  const request: UpdateUserRoleRequest = { role }
  return authRequest<UserResponse>(`/users/${encodeURIComponent(id)}/role`, {
    method: 'PATCH',
    body: request,
  })
}

// Deletes the user, their documents and the files (204). The API refuses the
// admin's own user (CANNOT_DELETE_OWN_USER) and the last admin (LAST_ADMIN).
export function deleteUser(id: string): Promise<void> {
  return authRequest<void>(`/users/${encodeURIComponent(id)}`, { method: 'DELETE' })
}
