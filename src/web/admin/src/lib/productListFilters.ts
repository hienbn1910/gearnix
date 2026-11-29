// The admin product list's search, filters and page live in the address bar, like the storefront's,
// so refresh, Back and links keep them. Anything invalid in the address is dropped.

export type ActiveFilter = 'all' | 'active' | 'inactive'

export type ProductListFilters = {
  q?: string
  categoryId?: string
  active: ActiveFilter
  page: number
}

export const productPageSize = 20
export const searchMaxLength = 200 // the API's product name limit
const maxPage = 10_000

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

export function readListFilters(params: URLSearchParams): ProductListFilters {
  const q = (params.get('q') ?? '').trim()
  const categoryId = params.get('categoryId') ?? ''
  const active = params.get('active')
  const pageText = params.get('page') ?? ''
  const page = /^\d{1,5}$/.test(pageText) ? Number(pageText) : 1
  return {
    q: q !== '' && q.length <= searchMaxLength ? q : undefined,
    categoryId: uuidPattern.test(categoryId) ? categoryId : undefined,
    active: active === 'active' || active === 'inactive' ? active : 'all',
    page: page >= 1 && page <= maxPage ? page : 1,
  }
}

/** The query string for these filters, without default values. */
export function writeListFilters(filters: ProductListFilters): string {
  const params = new URLSearchParams()
  if (filters.q) params.set('q', filters.q)
  if (filters.categoryId) params.set('categoryId', filters.categoryId)
  if (filters.active !== 'all') params.set('active', filters.active)
  if (filters.page > 1) params.set('page', String(filters.page))
  const query = params.toString()
  return query === '' ? '' : `?${query}`
}

/** The `GET /api/admin/products` query string. */
export function toAdminApiQuery(filters: ProductListFilters): string {
  const params = new URLSearchParams()
  if (filters.q) params.set('q', filters.q)
  if (filters.categoryId) params.set('categoryId', filters.categoryId)
  if (filters.active !== 'all') params.set('isActive', String(filters.active === 'active'))
  params.set('page', String(filters.page))
  params.set('pageSize', String(productPageSize))
  return params.toString()
}
