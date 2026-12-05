import { Component, type ReactNode } from 'react'

type ErrorBoundaryProps = {
  children: ReactNode
  // What to show when a page breaks.
  fallback: ReactNode
  // A new value clears the error. App passes the address, so Back or a link
  // to another page leaves the error page.
  resetKey: string
}

type ErrorBoundaryState = {
  hasError: boolean
  // The resetKey of the last render, to see when it changes.
  resetKey: string
}

// Catches an error thrown while React draws a page and shows the fallback in its
// place, so the user never sees a blank screen. It works like the global exception
// handler of the API, but for the screen. It does not catch errors in event
// handlers or in API calls: the pages already show those as messages.
// React has no hook for this, so it is the only class component of the app.
class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = { hasError: false, resetKey: this.props.resetKey }

  // React calls this when a component below throws, and logs the error itself.
  static getDerivedStateFromError(): Partial<ErrorBoundaryState> {
    return { hasError: true }
  }

  // React calls this before every render. A new address clears the error,
  // so the new page gets a chance to draw.
  static getDerivedStateFromProps(
    props: ErrorBoundaryProps,
    state: ErrorBoundaryState,
  ): Partial<ErrorBoundaryState> | null {
    return props.resetKey === state.resetKey ? null : { hasError: false, resetKey: props.resetKey }
  }

  render() {
    return this.state.hasError ? this.props.fallback : this.props.children
  }
}

export default ErrorBoundary
