import type { z } from 'zod'
import { ApiError } from '../api/client'

/** Field name → the message to show under that input. */
export type FieldErrors = Record<string, string>

/**
 * The first Zod message of each field. Nested fields are joined with dots (e.g. "specs.2.key"),
 * which is also the id of their input.
 */
export function zodFieldErrors(error: z.ZodError): FieldErrors {
  const errors: FieldErrors = {}
  for (const issue of error.issues) {
    const field = issue.path.map(String).join('.')
    if (!(field in errors)) errors[field] = issue.message
  }
  return errors
}

/**
 * Moves focus to the first field with an error, so keyboard and screen-reader users land on it. An error on a field
 * that has no input on the page (e.g. an id sent in the URL) is skipped.
 */
export function focusFirstError(errors: FieldErrors) {
  for (const field of Object.keys(errors)) {
    const input = document.getElementById(field)
    if (input !== null) {
      input.focus()
      return
    }
  }
}

/**
 * Field errors from a 400 response. The API's English text is never shown (Workflow.md §9),
 * so each field the API rejected gets a Vietnamese message.
 */
export function apiFieldErrors(error: unknown): FieldErrors {
  if (!(error instanceof ApiError)) return {}
  const errors: FieldErrors = {}
  for (const field of Object.keys(error.errors)) errors[field] = 'Giá trị này chưa hợp lệ.'
  return errors
}
