import type { z } from 'zod'
import { ApiError } from '../api/client'

/** Field name → the message to show under that input. */
export type FieldErrors = Record<string, string>

/** The first Zod message of each field. */
export function zodFieldErrors(error: z.ZodError): FieldErrors {
  const errors: FieldErrors = {}
  for (const issue of error.issues) {
    const field = String(issue.path[0] ?? '')
    if (!(field in errors)) errors[field] = issue.message
  }
  return errors
}

/** Moves focus to the first field with an error, so keyboard and screen-reader users land on it. */
export function focusFirstError(errors: FieldErrors) {
  const first = Object.keys(errors)[0]
  if (first !== undefined) document.getElementById(first)?.focus()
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
