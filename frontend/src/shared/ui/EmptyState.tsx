import type { ReactNode } from 'react'
import './EmptyState.css'

type EmptyStateProps = {
  title: string
  // One or two sentences that explain the situation.
  children?: ReactNode
  // What the user can do next, usually a button or a link.
  action?: ReactNode
  // 1 when the message is the whole page (it is then the page title), 2 inside a page.
  headingLevel?: 1 | 2
}

// The message for a place with nothing to show: an empty list, a page that does not exist.
function EmptyState({ title, children, action, headingLevel = 2 }: EmptyStateProps) {
  const Heading = headingLevel === 1 ? 'h1' : 'h2'

  return (
    <div className="empty-state">
      <Heading className="empty-state-title">{title}</Heading>
      {children && <p className="empty-state-text">{children}</p>}
      {action && <div className="empty-state-action">{action}</div>}
    </div>
  )
}

export default EmptyState
