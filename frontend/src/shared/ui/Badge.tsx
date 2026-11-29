import type { ReactNode } from 'react'
import './Badge.css'

type BadgeProps = {
  children: ReactNode
  // success: green, warning: amber, danger: red, neutral: grey.
  // The validity status of a document uses the first three.
  variant?: 'success' | 'warning' | 'danger' | 'neutral'
}

// A small label with a color, like "Valid" or "Coming soon".
// The text always says the meaning, so the color is never the only signal.
function Badge({ children, variant = 'neutral' }: BadgeProps) {
  return <span className={`badge badge-${variant}`}>{children}</span>
}

export default Badge
