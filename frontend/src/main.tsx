import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router'
import './styles/index.css'
import App from './app/App.tsx'
import AuthProvider from './features/auth/AuthProvider.tsx'

// BrowserRouter reads the address in the browser bar and lets every
// component below it use the routes, links and navigation.
// AuthProvider keeps the session and shares it with every page.
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <AuthProvider>
        <App />
      </AuthProvider>
    </BrowserRouter>
  </StrictMode>,
)
