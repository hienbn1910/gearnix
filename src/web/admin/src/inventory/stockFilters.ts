import type { components } from '../api/client'

export type StockOverviewResponse = components['schemas']['PagedResponseOfStockOverviewItem']

/**
 * Query keys of the stock screens, under one prefix: any stock change invalidates `adminStockKey` and refreshes them
 * all. Each kind of request has its own segment, so two requests never share a cache entry.
 */
export const adminStockKey = ['admin', 'stock'] as const
export const stockKeys = {
  overview: (filters: StockFilters) => [...adminStockKey, 'overview', filters] as const,
  item: (skuId: string, warehouseId: string) => [...adminStockKey, 'item', skuId, warehouseId] as const,
  movements: (skuId: string, warehouseId: string) => [...adminStockKey, 'movements', skuId, warehouseId] as const,
}

// The stock overview's filters and page live in the address bar, like the product list's, so refresh, Back and
// shared links keep them. Anything invalid in the address is dropped.

export type StockFilters = {
  warehouseId?: string
  skuId?: string
  lowStock: boolean
  page: number
}

export const stockPageSize = 20
const maxPage = 10_000

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

export function isUuid(text: string | null): text is string {
  return text !== null && uuidPattern.test(text)
}

export function readStockFilters(params: URLSearchParams): StockFilters {
  const warehouseId = params.get('warehouseId')
  const skuId = params.get('skuId')
  const pageText = params.get('page') ?? ''
  const page = /^\d{1,5}$/.test(pageText) ? Number(pageText) : 1
  return {
    warehouseId: isUuid(warehouseId) ? warehouseId : undefined,
    skuId: isUuid(skuId) ? skuId : undefined,
    lowStock: params.get('lowStock') === 'true',
    page: page >= 1 && page <= maxPage ? page : 1,
  }
}

/** The filters that are set; the address and the API use the same names. */
function filterParams(filters: StockFilters): URLSearchParams {
  const params = new URLSearchParams()
  if (filters.warehouseId) params.set('warehouseId', filters.warehouseId)
  if (filters.skuId) params.set('skuId', filters.skuId)
  if (filters.lowStock) params.set('lowStock', 'true')
  return params
}

/** The address query string for these filters, without default values. */
export function writeStockFilters(filters: StockFilters): string {
  const params = filterParams(filters)
  if (filters.page > 1) params.set('page', String(filters.page))
  const query = params.toString()
  return query === '' ? '' : `?${query}`
}

/** The `GET /api/admin/stock` query string. */
export function toStockApiQuery(filters: StockFilters): string {
  const params = filterParams(filters)
  params.set('page', String(filters.page))
  params.set('pageSize', String(stockPageSize))
  return params.toString()
}

/** The ledger page of one stock item. */
export function ledgerPath(skuId: string, warehouseId: string): string {
  return `/stock/ledger?${new URLSearchParams({ skuId, warehouseId }).toString()}`
}

/** The adjustment form of one stock item (Admin only). */
export function adjustmentPath(skuId: string, warehouseId: string): string {
  return `/stock/adjust?${new URLSearchParams({ skuId, warehouseId }).toString()}`
}
