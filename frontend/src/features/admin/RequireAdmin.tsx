import { Outlet } from 'react-router'
import NotFoundPage from '../../pages/NotFoundPage.tsx'
import { useAuth } from '../auth/AuthContext.ts'

// A route that only an admin can open. It goes inside RequireAuth, so the user is
// already signed in here. It works like RequireAuthorization("Admin") in the API.
//
// Anybody else sees "Page not found", so the app does not tell that the page exists.
// This only hides the screens: the API itself answers 403 to a user who is not an admin.
function RequireAdmin() {
  const { auth } = useAuth()

  if (auth.status !== 'signedIn' || auth.user.role !== 'Admin') {
    return <NotFoundPage />
  }

  return <Outlet />
}

export default RequireAdmin
