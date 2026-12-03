import { useQuery } from '@tanstack/react-query'
import { apiFetch, type components } from '../api/client'

export type Warehouse = components['schemas']['WarehouseResponse']
export type WarehouseListResponse = components['schemas']['PagedResponseOfWarehouseResponse']

/** The API's largest page. Warehouses are few (three in the demo), so one page holds them all for the selects. */
export const warehousePageSize = 100

export const adminWarehousesKey = ['admin', 'warehouses'] as const

/** Every warehouse, ordered by code, for warehouse selects (filters and forms). */
export function useAllWarehouses() {
  return useQuery({
    queryKey: [...adminWarehousesKey, 'all'],
    queryFn: ({ signal }) =>
      apiFetch<WarehouseListResponse>(`/api/admin/warehouses?page=1&pageSize=${warehousePageSize}`, { signal }),
  })
}
