// The product list's filters, sort and page live in the address bar, so refresh, Back and shared links
// show the same list. Anything invalid in the address is dropped instead of being sent to the API.

export const sortOptions = [
  { value: 'newest', label: 'Mới nhất' },
  { value: 'priceAsc', label: 'Giá tăng dần' },
  { value: 'priceDesc', label: 'Giá giảm dần' },
] as const

export type ProductSort = (typeof sortOptions)[number]['value']

export type ProductFilters = {
  categoryId?: string
  brand?: string
  minPrice?: number
  maxPrice?: number
  sort: ProductSort
  page: number
}

export const defaultSort: ProductSort = 'newest'
export const pageSize = 20

// The API's limits (Workflow.md §9): whole VND up to 1 billion, brand up to 100 characters, page up to 10,000.
export const maxPriceLimit = 1_000_000_000
export const brandMaxLength = 100
const maxPage = 10_000

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const wholeNumberPattern = /^\d{1,10}$/

function readWholeNumber(value: string | null, max: number): number | undefined {
  if (value === null || !wholeNumberPattern.test(value)) return undefined
  const number = Number(value)
  return number <= max ? number : undefined
}

function isSort(value: string | null): value is ProductSort {
  return sortOptions.some((option) => option.value === value)
}

/** Reads the filters from the query string. */
export function readFilters(params: URLSearchParams): ProductFilters {
  const categoryId = params.get('categoryId') ?? ''
  const brand = (params.get('brand') ?? '').trim()
  const sort = params.get('sort')
  const minPrice = readWholeNumber(params.get('minPrice'), maxPriceLimit)
  let maxPrice = readWholeNumber(params.get('maxPrice'), maxPriceLimit)
  if (minPrice !== undefined && maxPrice !== undefined && maxPrice < minPrice) maxPrice = undefined

  const page = readWholeNumber(params.get('page'), maxPage)
  return {
    categoryId: uuidPattern.test(categoryId) ? categoryId : undefined,
    brand: brand !== '' && brand.length <= brandMaxLength ? brand : undefined,
    minPrice,
    maxPrice,
    sort: isSort(sort) ? sort : defaultSort,
    page: page !== undefined && page >= 1 ? page : 1,
  }
}

/** The brand and price part of the filters, edited together in the filter form. */
export type FilterValues = Pick<ProductFilters, 'brand' | 'minPrice' | 'maxPrice'>

/** The query string for these filters, without default values, so links stay short. */
export function writeFilters(filters: ProductFilters): string {
  const params = new URLSearchParams()
  if (filters.categoryId) params.set('categoryId', filters.categoryId)
  if (filters.brand) params.set('brand', filters.brand)
  if (filters.minPrice !== undefined) params.set('minPrice', String(filters.minPrice))
  if (filters.maxPrice !== undefined) params.set('maxPrice', String(filters.maxPrice))
  if (filters.sort !== defaultSort) params.set('sort', filters.sort)
  if (filters.page > 1) params.set('page', String(filters.page))
  const query = params.toString()
  return query === '' ? '' : `?${query}`
}

/** The `GET /api/products` query string for these filters. */
export function toApiQuery(filters: ProductFilters): string {
  const params = new URLSearchParams(writeFilters(filters))
  params.set('sort', filters.sort)
  params.set('page', String(filters.page))
  params.set('pageSize', String(pageSize))
  return params.toString()
}
