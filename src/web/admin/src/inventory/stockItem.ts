import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '../api/client'
import { type StockOverviewResponse, stockKeys } from './stockFilters'

/**
 * One stock item (SKU, warehouse and its numbers), read from the stock overview filtered by both ids, so no extra
 * endpoint is needed. `data` is `undefined` while loading and `null` when the warehouse has no stock of the SKU.
 */
export function useStockItem(skuId: string, warehouseId: string) {
  return useQuery({
    queryKey: stockKeys.item(skuId, warehouseId),
    queryFn: async ({ signal }) => {
      const query = new URLSearchParams({ skuId, warehouseId, page: '1', pageSize: '1' })
      const page = await apiFetch<StockOverviewResponse>(`/api/admin/stock?${query.toString()}`, { signal })
      return page.items[0] ?? null
    },
  })
}
