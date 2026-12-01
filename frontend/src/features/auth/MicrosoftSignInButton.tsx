import './MicrosoftSignInButton.css'

// The way in with a Microsoft account (personal, work or school), under the form of the
// sign-in and sign-up pages. One button serves both: a new person gets an account, and
// a known one signs in.
//
// It is a plain link, not a Button with fetch: /api/auth/microsoft/start answers with a
// redirect to Microsoft, and the whole browser page must follow it (a fetch would follow
// it in the background, where the person cannot sign in). For the same reason it is <a>
// and not the router's <Link>, which changes pages inside React without asking the server.
function MicrosoftSignInButton() {
  return (
    <div className="microsoft-sign-in">
      <div className="microsoft-sign-in-divider">
        <span>or</span>
      </div>
      <a className="button microsoft-sign-in-button" href="/api/auth/microsoft/start">
        <MicrosoftLogo />
        Sign in with Microsoft
      </a>
    </div>
  )
}

// The four squares of the Microsoft logo, in its colors. aria-hidden: the text of the
// link already says "Microsoft", so a screen reader does not need the picture.
function MicrosoftLogo() {
  return (
    <svg
      className="microsoft-sign-in-logo"
      width="21"
      height="21"
      viewBox="0 0 21 21"
      aria-hidden="true"
      focusable="false"
    >
      <rect x="0" y="0" width="10" height="10" fill="#F25022" />
      <rect x="11" y="0" width="10" height="10" fill="#7FBA00" />
      <rect x="0" y="11" width="10" height="10" fill="#00A4EF" />
      <rect x="11" y="11" width="10" height="10" fill="#FFB900" />
    </svg>
  )
}

export default MicrosoftSignInButton
