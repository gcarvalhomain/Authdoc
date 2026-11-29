import { fieldDescribedBy } from './field.ts'
import './Input.css'

export type SelectOption = {
  value: string
  label: string
}

type SelectProps = {
  label: string
  name: string
  value: string
  onChange: (value: string) => void
  options: SelectOption[]
  // The first, empty option, like "Choose a country". It is shown while
  // nothing is chosen, so the form never picks a value for the user.
  placeholder: string
  hint?: string
  error?: string
  disabled?: boolean
}

// A list to choose one value from, with the same label, help text and error as Input.
function Select({
  label,
  name,
  value,
  onChange,
  options,
  placeholder,
  hint,
  error,
  disabled = false,
}: SelectProps) {
  return (
    <div className="field">
      <label className="field-label" htmlFor={name}>
        {label}
      </label>
      <select
        className={error ? 'field-input field-select field-input-error' : 'field-input field-select'}
        id={name}
        name={name}
        value={value}
        disabled={disabled}
        aria-invalid={error ? true : undefined}
        aria-describedby={fieldDescribedBy(name, hint, error)}
        onChange={(event) => onChange(event.target.value)}
      >
        <option value="">{placeholder}</option>
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
      {hint && (
        <small className="field-hint" id={`${name}-hint`}>
          {hint}
        </small>
      )}
      {error && (
        <small className="field-error" id={`${name}-error`}>
          {error}
        </small>
      )}
    </div>
  )
}

export default Select
