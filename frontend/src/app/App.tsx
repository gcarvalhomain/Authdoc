import { Route, Routes, useLocation } from 'react-router'
import RequireAuth from '../features/auth/RequireAuth.tsx'
import RequireAdmin from '../features/admin/RequireAdmin.tsx'
import UsersPage from '../features/admin/UsersPage.tsx'
import EditUserPage from '../features/admin/EditUserPage.tsx'
import AccountPage from '../features/auth/AccountPage.tsx'
import ChangePasswordPage from '../features/auth/ChangePasswordPage.tsx'
import DeleteAccountPage from '../features/auth/DeleteAccountPage.tsx'
import DocumentsPage from '../features/documents/DocumentsPage.tsx'
import EditDocumentPage from '../features/documents/EditDocumentPage.tsx'
import ErrorBoundary from './ErrorBoundary.tsx'
import ErrorPage from '../pages/ErrorPage.tsx'
import HomePage from '../pages/HomePage.tsx'
import LoginPage from '../features/auth/LoginPage.tsx'
import MicrosoftCallbackPage from '../features/auth/MicrosoftCallbackPage.tsx'
import NewDocumentPage from '../features/documents/NewDocumentPage.tsx'
import NotFoundPage from '../pages/NotFoundPage.tsx'
import RegisterPage from '../features/auth/RegisterPage.tsx'
import SetPasswordPage from '../features/auth/SetPasswordPage.tsx'

// The map of the app: each address shows one page.
// It works like the MapGet calls in the API, but in the browser.
function App() {
  const location = useLocation()

  // A page that throws while it draws shows ErrorPage instead of a blank screen.
  return (
    <ErrorBoundary fallback={<ErrorPage />} resetKey={location.pathname}>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
        {/* Public: the person is not signed in yet when Microsoft sends them back here. */}
        <Route path="/sign-in/microsoft" element={<MicrosoftCallbackPage />} />
        {/* The routes inside RequireAuth need a signed-in user. */}
        <Route element={<RequireAuth />}>
          <Route path="/account" element={<AccountPage />} />
          <Route path="/account/password" element={<ChangePasswordPage />} />
          <Route path="/account/password/set" element={<SetPasswordPage />} />
          <Route path="/account/delete" element={<DeleteAccountPage />} />
          <Route path="/documents" element={<DocumentsPage />} />
          <Route path="/documents/new" element={<NewDocumentPage />} />
          {/* ":id" is a part of the address that the page reads with useParams. */}
          <Route path="/documents/:id/edit" element={<EditDocumentPage />} />
          {/* The admin area: inside RequireAuth, and only for the Admin role. */}
          <Route element={<RequireAdmin />}>
            <Route path="/admin/users" element={<UsersPage />} />
            <Route path="/admin/users/:id/edit" element={<EditUserPage />} />
          </Route>
        </Route>
        {/* "*" matches any address that no route above matched. */}
        <Route path="*" element={<NotFoundPage />} />
      </Routes>
    </ErrorBoundary>
  )
}

export default App
