import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError, apiFetch, type components } from '../api/client'
import { useCustomerId } from '../auth/useCurrentUser'
import { orderKey } from '../orders/useOrders'

type StartedPayment = components['schemas']['StartPaymentResponse']
export type SimulatePaymentRequest = components['schemas']['SimulatePaymentRequest']

/**
 * Starts a new payment for an unpaid order. The answer says which page the customer goes to next. `onRefused` is called
 * when the order can no longer be paid, after its real status has been loaded.
 */
export function useStartPayment(orderId: string, onRefused: (error: ApiError) => void) {
  const queryClient = useQueryClient()
  const customerId = useCustomerId()
  return useMutation({
    mutationFn: () =>
      apiFetch<StartedPayment>(`/api/orders/${encodeURIComponent(orderId)}/payments`, { method: 'POST' }),
    onError: async (error) => {
      // The order was paid, cancelled or became overdue in the meantime: show what it is now.
      if (error instanceof ApiError && error.status === 409) {
        await queryClient.invalidateQueries({ queryKey: orderKey(customerId, orderId) })
        onRefused(error)
      }
    },
  })
}

/**
 * Tells the mock gateway how to settle the payment. Success only means that the gateway accepted it: the order changes
 * when the gateway's webhook has been handled (Workflow.md §7.9).
 */
export function useSimulatePayment(paymentId: string) {
  return useMutation({
    mutationFn: (request: SimulatePaymentRequest) =>
      apiFetch<void>(`/api/mock-gateway/payments/${encodeURIComponent(paymentId)}/simulate`, {
        method: 'POST',
        body: request,
      }),
  })
}
