// The one place that calls the API. Every request goes to the same origin (ADR 0009),
// so the HttpOnly auth cookie is sent automatically (ADR 0004).

export type { components } from './schema'

const unsafeMethods = new Set(['POST', 'PUT', 'PATCH', 'DELETE'])

/** A failed API call: the HTTP status, the stable error `code` (Workflow.md §9) and field errors. */
export class ApiError extends Error {
  readonly status: number
  readonly code: string
  /** Field errors from a 400 response, keyed by camelCase field name. */
  readonly errors: Record<string, string[]>
  /** The SKUs a 409 is about (`out_of_stock`, `sku_unavailable`); empty for every other error. */
  readonly skuIds: string[]

  constructor(status: number, code: string, errors: Record<string, string[]> = {}, skuIds: string[] = []) {
    super(`API error ${status}: ${code}`)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.errors = errors
    this.skuIds = skuIds
  }
}

/** The status used when the API could not be reached at all. */
const networkErrorStatus = 0

/** The code for a status when the body has none (e.g. a proxy answered); mirrors the API's ErrorCodes.ForStatus. */
const codeForStatus: Record<number, string> = {
  400: 'validation_failed',
  401: 'unauthorized',
  403: 'forbidden',
  404: 'not_found',
  409: 'conflict',
  429: 'rate_limited',
  503: 'service_unavailable',
}

type RequestOptions = {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'
  body?: unknown
  /** Sent as the `Idempotency-Key` header, so repeating the request is safe (Workflow.md §7.7). */
  idempotencyKey?: string
  signal?: AbortSignal
}

/**
 * Calls the API and returns the JSON body typed as `T`, or throws an `ApiError`.
 * `T` must come from the generated schema; the response itself is not checked at run time.
 * For an endpoint that answers without a body (202 Accepted, 204 No Content), call it as `apiFetch<void>`.
 */
export async function apiFetch<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? 'GET'
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (unsafeMethods.has(method)) headers['X-CSRF'] = '1' // CSRF protection (ADR 0006)
  if (options.body !== undefined) headers['Content-Type'] = 'application/json'
  if (options.idempotencyKey !== undefined) headers['Idempotency-Key'] = options.idempotencyKey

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
    throw new ApiError(networkErrorStatus, 'network_error')
  }

  if (!response.ok) throw await toApiError(response)
  if (response.status === 202 || response.status === 204) return undefined as T
  try {
    return (await response.json()) as T
  } catch {
    throw new ApiError(response.status, 'internal_error') // a success status without a JSON body
  }
}

/** Reads a ProblemDetails body. A body that is not ProblemDetails (e.g. from a proxy) still gives an error. */
async function toApiError(response: Response): Promise<ApiError> {
  const fallbackCode =
    codeForStatus[response.status] ?? (response.status >= 500 ? 'internal_error' : 'bad_request')
  try {
    const body: unknown = await response.json()
    if (typeof body === 'object' && body !== null) {
      const { code, errors, skuIds } = body as { code?: unknown; errors?: unknown; skuIds?: unknown }
      return new ApiError(
        response.status,
        typeof code === 'string' ? code : fallbackCode,
        isFieldErrors(errors) ? errors : {},
        isTextList(skuIds) ? skuIds : [],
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
    Object.values(value).every(isTextList)
  )
}

function isTextList(value: unknown): value is string[] {
  return Array.isArray(value) && value.every((item) => typeof item === 'string')
}
