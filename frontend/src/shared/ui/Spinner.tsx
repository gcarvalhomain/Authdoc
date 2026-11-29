import './Spinner.css'

type SpinnerProps = {
  // The text next to the circle, which a screen reader also reads.
  label?: string
}

// A turning circle with a text, while the page waits for the API.
function Spinner({ label = 'Loading...' }: SpinnerProps) {
  return (
    // role="status": a screen reader says the text when the user is not busy.
    <div className="spinner" role="status">
      <span className="spinner-circle" aria-hidden="true" />
      <span>{label}</span>
    </div>
  )
}

export default Spinner
