/**
 * The page to go to after sign-in or register: only a path on this site, otherwise "/".
 * A value such as "//evil.example" or "/\evil.example" looks like a path but makes the browser leave the site
 * (an open redirect), so the value is resolved the way the browser would and its origin is checked.
 */
export function safeReturnTo(value: string | null): string {
  if (value === null || !value.startsWith('/')) return '/'
  try {
    const url = new URL(value, window.location.origin)
    if (url.origin !== window.location.origin) return '/'
    return `${url.pathname}${url.search}${url.hash}`
  } catch {
    return '/'
  }
}

/** The sign-in or register link that brings the user back to `path` afterwards. */
export function withReturnTo(page: '/login' | '/register', path: string): string {
  return path === '/' ? page : `${page}?returnTo=${encodeURIComponent(path)}`
}
