import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef } from 'react'
import { ApiError, apiFetch, type components } from '../api/client'
import { useCustomerId } from '../auth/useCurrentUser'
import { type CartLine, cartQuery } from '../cart/useCart'

type CreateOrderRequest = components['schemas']['CreateOrderRequest']
type OrderCreated = components['schemas']['OrderCreatedResponse']
export type ShippingDetails = Omit<CreateOrderRequest, 'items'>

/** What the customer saw and confirmed by pressing the order button. Only ids and quantities are sent, never prices. */
export type ConfirmedOrder = {
  lines: CartLine[]
  total: number | string
  shipping: ShippingDetails
}

/**
 * Places the order. An unchanged request is always sent with the same idempotency key, so pressing the button again
 * after a lost answer returns the order that was already created instead of a second one (Workflow.md §7.7). The key
 * lives in memory only and is replaced as soon as the lines or the shipping details differ.
 */
export function usePlaceOrder() {
  const queryClient = useQueryClient()
  const customerId = useCustomerId()
  const attempt = useRef<{ body: string; key: string } | null>(null)
  return useMutation({
    mutationFn: ({ lines, shipping }: ConfirmedOrder) => {
      const request: CreateOrderRequest = {
        ...shipping,
        items: lines.map(({ skuId, quantity }) => ({ skuId, quantity })),
      }
      const body = JSON.stringify(request)
      if (attempt.current?.body !== body) attempt.current = { body, key: crypto.randomUUID() }
      return apiFetch<OrderCreated>('/api/orders', {
        method: 'POST',
        body: request,
        idempotencyKey: attempt.current.key,
      })
    },
    // A new order took its lines out of the cart; a refusal means that a stock status or a SKU has changed.
    onSettled: () => void queryClient.invalidateQueries({ queryKey: cartQuery(customerId).queryKey }),
  })
}

/**
 * Whether the order may exist although the request failed: there was no answer, or the server broke off. Any 4xx
 * means that no order was created.
 */
export function mayHaveBeenPlaced(error: unknown): boolean {
  return !(error instanceof ApiError && error.status >= 400 && error.status < 500)
}
