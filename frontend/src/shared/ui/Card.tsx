import type { ReactNode } from 'react'
import './Card.css'

type CardProps = {
  children: ReactNode
  // Extra classes for the page that uses the card, like a maximum width.
  className?: string
}

// A white box with a border and a soft shadow, for a form or a block of content.
function Card({ children, className }: CardProps) {
  return <div className={className ? `card ${className}` : 'card'}>{children}</div>
}

export default Card
