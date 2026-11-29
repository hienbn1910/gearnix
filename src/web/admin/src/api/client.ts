// The one place that calls the API. Every request goes to the same origin (ADR 0009),
// so the HttpOnly auth cookie is sent automatically (ADR 0004).

export type { components } from './schema'

const UnsafeMethods = new Set(['POST', 'PUT', 'PATCH', 'DELETE'])

/** A failed API call: the HTTP status, the stable error `code` (Workflow.md §9) and field errors. */
export class ApiError extends Error {
  readonly status: number
  readonly code: string
  /** Field errors from a 400 response, keyed by camelCase field name. */
  readonly errors: Record<string, string[]>

  constructor(status: number, code: string, errors: Record<string, string[]> = {}) {
    super(`API error ${status}: ${code}`)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.errors = errors
  }
}

/** The status used when the API could not be reached at all. */
export const NetworkErrorStatus = 0

type RequestOptions = {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  body?: unknown
  signal?: AbortSignal
}

/**
 * Calls the API and returns the JSON body typed as `T`, or throws an `ApiError`.
 * `T` must come from the generated schema; the response itself is not checked at run time.
 */
export async function apiFetch<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? 'GET'
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (UnsafeMethods.has(method)) headers['X-CSRF'] = '1' // CSRF protection (ADR 0006)
  if (options.body !== undefined) headers['Content-Type'] = 'application/json'

  let response: Response
  try {
    response = await fetch(path, {
      method,
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      credentials: 'same-origin',
      signal: options.signal,
    })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    throw new ApiError(NetworkErrorStatus, 'network_error')
  }

  if (!response.ok) throw await toApiError(response)
  if (response.status === 204) return undefined as T
  return (await response.json()) as T
}

/** Reads a ProblemDetails body. A body that is not ProblemDetails (e.g. from a proxy) still gives an error. */
async function toApiError(response: Response): Promise<ApiError> {
  const fallbackCode = response.status >= 500 ? 'internal_error' : 'bad_request'
  try {
    const body: unknown = await response.json()
    if (typeof body === 'object' && body !== null) {
      const { code, errors } = body as { code?: unknown; errors?: unknown }
      return new ApiError(
        response.status,
        typeof code === 'string' ? code : fallbackCode,
        isFieldErrors(errors) ? errors : {},
      )
    }
  } catch {
    // Not JSON: fall through.
  }
  return new ApiError(response.status, fallbackCode)
}

function isFieldErrors(value: unknown): value is Record<string, string[]> {
  return (
    typeof value === 'object' &&
    value !== null &&
    Object.values(value).every((v) => Array.isArray(v) && v.every((m) => typeof m === 'string'))
  )
}
