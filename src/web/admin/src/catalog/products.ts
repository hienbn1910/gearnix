import { useQuery } from '@tanstack/react-query'
import { apiFetch, type components } from '../api/client'

export type Product = components['schemas']['ProductResponse']
export type Sku = components['schemas']['SkuResponse']

export const adminProductsKey = ['admin', 'products'] as const
export const adminProductKey = (id: string) => ['admin', 'product', id] as const

/** One product with all its SKUs, active or not. */
export function useAdminProduct(id: string) {
  return useQuery({
    queryKey: adminProductKey(id),
    queryFn: ({ signal }) => apiFetch<Product>(`/api/admin/products/${encodeURIComponent(id)}`, { signal }),
  })
}
