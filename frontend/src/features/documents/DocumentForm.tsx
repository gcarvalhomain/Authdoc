import { useEffect, useState, type SubmitEvent } from 'react'
import {
  emptyFormErrors,
  toFormErrors,
  type FieldByCode,
  type FormErrors,
} from '../../shared/errors/formErrors.ts'
import { getErrorMessage } from '../../shared/errors/errorMessages.ts'
import type { CountryOption, DocumentRequest } from '../../api/types.ts'
import Alert from '../../shared/ui/Alert.tsx'
import Button from '../../shared/ui/Button.tsx'
import Input from '../../shared/ui/Input.tsx'
import Select from '../../shared/ui/Select.tsx'
import TextArea from '../../shared/ui/TextArea.tsx'
import { getDocumentTypes } from './api.ts'
import {
  documentLimits,
  numberHint,
  numberMatchesType,
  toDocumentRequest,
  type DocumentFormValues,
} from './documentHelpers.ts'
import './DocumentForm.css'

type DocumentField = keyof DocumentFormValues

// The validation codes of POST and PUT /api/documents (see "Error format" in
// docs/api.md), and the field that shows each one. Any other error, like no connection
// or DOCUMENT_NOT_FOUND, shows at the top of the form.
const fieldByCode: FieldByCode<DocumentField> = {
  COUNTRY_REQUIRED: 'country',
  COUNTRY_INVALID: 'country',
  TYPE_REQUIRED: 'type',
  TYPE_INVALID: 'type',
  NAME_REQUIRED: 'name',
  NAME_TOO_LONG: 'name',
  NUMBER_REQUIRED: 'number',
  NUMBER_TOO_LONG: 'number',
  NUMBER_INVALID: 'number',
  DESCRIPTION_TOO_LONG: 'description',
  ISSUED_AT_REQUIRED: 'issuedAt',
  ISSUED_AT_IN_FUTURE: 'issuedAt',
  // The rule compares two dates, but the expiry date is the one to fix.
  EXPIRES_AT_BEFORE_ISSUED_AT: 'expiresAt',
}

// The same text as the API message for NUMBER_INVALID.
const numberInvalidMessage = 'Number does not match the format of this document type'

// The list of countries and types comes from the API, so the form waits for it.
// attempt counts the tries, so "Try again" can start a new one.
type TypesResult =
  | { status: 'loading'; attempt: number }
  | { status: 'ready'; attempt: number; countries: CountryOption[] }
  | { status: 'error'; attempt: number; message: string }

type DocumentFormProps = {
  initialValues: DocumentFormValues
  submitLabel: string
  submittingLabel: string
  // The page decides what Save does (create or update) and where to go after it.
  // If it throws, the form shows the error and the user can try again.
  onSave: (request: DocumentRequest) => Promise<void>
  onCancel: () => void
}

// The form of a document. The new page and the edit page both use it:
// the fields, the errors and the buttons are the same, only Save is different.
function DocumentForm({
  initialValues,
  submitLabel,
  submittingLabel,
  onSave,
  onCancel,
}: DocumentFormProps) {
  // One state for all the fields, because they are saved together.
  const [values, setValues] = useState(initialValues)
  const [errors, setErrors] = useState<FormErrors<DocumentField>>(emptyFormErrors)
  const [isSubmitting, setIsSubmitting] = useState(false)
  const [types, setTypes] = useState<TypesResult>({ status: 'loading', attempt: 0 })

  // Loads the countries and types when the form opens, and again after "Try again".
  // Like OnInitializedAsync in Blazor: the page is drawn first, then the data arrives.
  useEffect(() => {
    let ignore = false
    getDocumentTypes()
      .then((response) => {
        if (!ignore) {
          setTypes({ status: 'ready', attempt: types.attempt, countries: response.countries })
        }
      })
      .catch((caught: unknown) => {
        if (!ignore) {
          setTypes({ status: 'error', attempt: types.attempt, message: getErrorMessage(caught) })
        }
      })

    return () => {
      ignore = true
    }
  }, [types.attempt])

  function tryAgain() {
    setTypes((current) => ({ status: 'loading', attempt: current.attempt + 1 }))
  }

  if (types.status === 'loading') {
    return <p className="document-form-message">Loading document types...</p>
  }

  if (types.status === 'error') {
    return (
      <div>
        <Alert variant="error">{types.message}</Alert>
        <Button onClick={tryAgain}>Try again</Button>
      </div>
    )
  }

  // Everything below is computed from the state on every render, like a property
  // with only a getter in C#: there is no second copy that could get out of date.
  const countries = types.countries
  const country = countries.find((option) => option.code === values.country)
  const countryTypes = country?.types ?? []
  const selectedType = countryTypes.find((option) => option.code === values.type)

  function labelOf(typeCode: string): string | undefined {
    return countryTypes.find((option) => option.code === typeCode)?.label
  }

  // Returns the onChange of one field. It copies the old values ({ ...current })
  // and changes only this field: React needs a new object to see a change.
  function changeField(field: DocumentField) {
    return (value: string) => setValues((current) => ({ ...current, [field]: value }))
  }

  // A new country keeps the type only when that country has it too.
  function changeCountry(countryCode: string) {
    const newTypes = countries.find((option) => option.code === countryCode)?.types ?? []
    setValues((current) => {
      const keepsType = newTypes.some((option) => option.code === current.type)
      if (keepsType) {
        return { ...current, country: countryCode }
      }

      // The name was the label of the old type, filled in by the form: clear it too.
      const nameWasLabel = current.name === labelOf(current.type)
      return { ...current, country: countryCode, type: '', name: nameWasLabel ? '' : current.name }
    })
  }

  // The name starts as the label of the type ("Passport"). The user can change it;
  // a name the user typed is never replaced.
  function changeType(typeCode: string) {
    setValues((current) => {
      const nameWasLabel = current.name === '' || current.name === labelOf(current.type)
      return { ...current, type: typeCode, name: nameWasLabel ? (labelOf(typeCode) ?? '') : current.name }
    })
  }

  async function handleSubmit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()

    // The same check as the API, before the call, so the user sees the mistake at once.
    // The API still checks every number.
    if (selectedType && !numberMatchesType(selectedType, values.number)) {
      setErrors({ fields: { number: numberInvalidMessage }, form: null })
      return
    }

    setErrors(emptyFormErrors())
    setIsSubmitting(true)

    try {
      await onSave(toDocumentRequest(values))
      // It worked: the page has already moved to another address,
      // so the form does not change its state anymore.
    } catch (caught) {
      setErrors(toFormErrors(caught, fieldByCode))
      setIsSubmitting(false)
    }
  }

  return (
    <form className="document-form" onSubmit={handleSubmit} noValidate>
      {errors.form && <Alert variant="error">{errors.form}</Alert>}

      <Select
        label="Country"
        name="country"
        placeholder="Choose a country"
        options={countries.map((option) => ({ value: option.code, label: option.name }))}
        value={values.country}
        onChange={changeCountry}
        error={errors.fields.country}
        disabled={isSubmitting}
      />
      <Select
        label="Type"
        name="type"
        placeholder={country ? 'Choose a type' : 'Choose a country first'}
        options={countryTypes.map((option) => ({ value: option.code, label: option.label }))}
        value={values.type}
        onChange={changeType}
        error={errors.fields.type}
        disabled={isSubmitting || !country}
      />
      <Input
        label="Name"
        name="name"
        hint="Your own label, like My passport."
        maxLength={documentLimits.name}
        value={values.name}
        onChange={changeField('name')}
        error={errors.fields.name}
        disabled={isSubmitting}
      />
      <Input
        label="Number"
        name="number"
        hint={selectedType ? numberHint(selectedType) : undefined}
        maxLength={documentLimits.number}
        value={values.number}
        onChange={changeField('number')}
        error={errors.fields.number}
        disabled={isSubmitting}
      />

      {/* The two dates side by side on a wide screen. */}
      <div className="document-form-dates">
        <Input
          label="Issue date"
          name="issuedAt"
          type="date"
          value={values.issuedAt}
          onChange={changeField('issuedAt')}
          error={errors.fields.issuedAt}
          disabled={isSubmitting}
        />
        <Input
          label="Expiry date (optional)"
          name="expiresAt"
          type="date"
          value={values.expiresAt}
          onChange={changeField('expiresAt')}
          error={errors.fields.expiresAt}
          disabled={isSubmitting}
        />
      </div>

      <TextArea
        label="Description (optional)"
        name="description"
        maxLength={documentLimits.description}
        value={values.description}
        onChange={changeField('description')}
        error={errors.fields.description}
        disabled={isSubmitting}
      />

      <div className="document-form-actions">
        <Button type="submit" variant="primary" disabled={isSubmitting}>
          {isSubmitting ? submittingLabel : submitLabel}
        </Button>
        <Button onClick={onCancel} disabled={isSubmitting}>
          Cancel
        </Button>
      </div>
    </form>
  )
}

export default DocumentForm
