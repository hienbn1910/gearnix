import { queryOptions, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'
import { customerKey } from '../auth/customerData'
import { useCustomerId } from '../auth/useCurrentUser'
import { errorMessage } from '../lib/messages'

type Cart = components['schemas']['CartResponse']
export type CartLine = components['schemas']['CartLineResponse']
type SetCartItemRequest = components['schemas']['SetCartItemRequest']

/** The most units of one SKU a cart line can hold (Workflow.md §7.6); the API checks the same limit. */
export const maxQuantityPerSku = 5

/** The quantities a customer can choose from. */
export const quantityOptions = Array.from({ length: maxQuantityPerSku }, (_, index) => index + 1)

export function cartQuery(customerId: string | undefined) {
  return queryOptions({
    queryKey: [...customerKey(customerId), 'cart'],
    queryFn: ({ signal }) => apiFetch<Cart>('/api/cart', { signal }),
    enabled: customerId !== undefined,
  })
}

export function useCart() {
  return useQuery(cartQuery(useCustomerId()))
}

// Cart changes run one after another, so quick clicks reach the API in the order they were made.
const oneAtATime = { id: 'cart' }

/** Every cart change answers with the whole cart, which replaces the cached one. */
function useStoreCart() {
  const queryClient = useQueryClient()
  const { queryKey } = cartQuery(useCustomerId())
  return async (cart: Cart) => {
    await queryClient.cancelQueries({ queryKey }) // an older answer still on its way must not overwrite this one
    queryClient.setQueryData(queryKey, cart)
  }
}

/** After a refused change the cart is read again: the line may have become unavailable, or be gone. */
function useReloadCart() {
  const queryClient = useQueryClient()
  const { queryKey } = cartQuery(useCustomerId())
  return () => void queryClient.invalidateQueries({ queryKey })
}

const itemPath = (skuId: string) => `/api/cart/items/${encodeURIComponent(skuId)}`

function putQuantity(skuId: string, quantity: number) {
  const body: SetCartItemRequest = { quantity }
  return apiFetch<Cart>(itemPath(skuId), { method: 'PUT', body })
}

export type AddToCartResult = { added: true } | { added: false; quantityInCart: number }

/**
 * Adds units of a SKU to what the cart already holds. The API sets a quantity instead of adding to it, so the current
 * cart is read first; not from the cache, which another tab may have made outdated. A total above the limit is
 * not sent.
 */
export function useAddToCart(skuId: string) {
  const queryClient = useQueryClient()
  const query = cartQuery(useCustomerId())
  const storeCart = useStoreCart()
  return useMutation({
    scope: oneAtATime,
    mutationFn: async (quantity: number): Promise<AddToCartResult> => {
      const cart = await queryClient.fetchQuery({ ...query, staleTime: 0 })
      const quantityInCart = Number(cart.items.find((line) => line.skuId === skuId)?.quantity ?? 0)
      if (quantityInCart + quantity > maxQuantityPerSku) return { added: false, quantityInCart }
      await storeCart(await putQuantity(skuId, quantityInCart + quantity))
      return { added: true }
    },
  })
}

export function useSetQuantity(skuId: string) {
  return useMutation({
    scope: oneAtATime,
    mutationFn: (quantity: number) => putQuantity(skuId, quantity),
    onSuccess: useStoreCart(),
    onError: useReloadCart(),
  })
}

/** `onRemoved` belongs to the hook, not to `mutate`: those callbacks are skipped once the line's component is gone. */
export function useRemoveLine(skuId: string, onRemoved: () => void) {
  const storeCart = useStoreCart()
  return useMutation({
    scope: oneAtATime,
    mutationFn: () => apiFetch<Cart>(itemPath(skuId), { method: 'DELETE' }),
    onSuccess: async (cart) => {
      await storeCart(cart)
      onRemoved()
    },
    onError: useReloadCart(),
  })
}

/** For the cart, "not found" means that the SKU can no longer be ordered: the API does not tell the two apart. */
export function cartErrorMessage(error: unknown): string {
  if (error instanceof ApiError && error.status === 404) return 'Sản phẩm này vừa ngừng bán.'
  return errorMessage(error)
}
