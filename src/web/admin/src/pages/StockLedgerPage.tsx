import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { apiFetch, type components } from '../api/client'
import { ErrorMessage } from '../components/ErrorMessage'
import { formatDateTime } from '../lib/dates'
import { isUuid } from '../inventory/stockFilters'
import { NotFoundPage } from './NotFoundPage'

type StockOverviewResponse = components['schemas']['PagedResponseOfStockOverviewItem']
type LedgerPage = components['schemas']['KeysetResponseOfStockLedgerItem']
type MovementType = components['schemas']['StockMovementType']

const movementTypes: Record<MovementType, string> = {
  Receipt: 'Nhập kho',
  Shipment: 'Xuất kho',
  Adjustment: 'Điều chỉnh',
}

/**
 * The stock ledger of one stock item, newest first (Warehouse staff and Admins). Older movements load with
 * "Xem thêm", which follows the API's cursor (keyset pagination, W2-05), so a long ledger stays fast.
 */
export function StockLedgerPage() {
  const [searchParams] = useSearchParams()
  const skuId = searchParams.get('skuId')
  const warehouseId = searchParams.get('warehouseId')
  if (!isUuid(skuId) || !isUuid(warehouseId)) {
    return <NotFoundPage />
  }

  // The key resets the loaded pages when another stock item opens.
  return <Ledger key={`${skuId}-${warehouseId}`} skuId={skuId} warehouseId={warehouseId} />
}

function Ledger({ skuId, warehouseId }: { skuId: string; warehouseId: string }) {
  // The header (SKU and warehouse names) comes from the stock overview filtered to this one stock item.
  const stockItem = useQuery({
    queryKey: ['admin', 'stock', { skuId, warehouseId, lowStock: false, page: 1 }],
    queryFn: ({ signal }) =>
      apiFetch<StockOverviewResponse>(
        `/api/admin/stock?${new URLSearchParams({ skuId, warehouseId, page: '1', pageSize: '1' }).toString()}`,
        { signal },
      ),
  })
  const item = stockItem.data?.items[0]

  const movements = useInfiniteQuery({
    queryKey: ['admin', 'stock', 'movements', skuId, warehouseId],
    queryFn: ({ pageParam, signal }) => {
      const query = new URLSearchParams({ skuId, warehouseId })
      if (pageParam !== null) query.set('cursor', pageParam)
      return apiFetch<LedgerPage>(`/api/admin/stock/movements?${query.toString()}`, { signal })
    },
    initialPageParam: null as string | null,
    getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
  })
  const rows = movements.data?.pages.flatMap((page) => page.items) ?? []

  return (
    <div>
      <title>{`Gearnix Admin — Sổ kho${item ? ` ${item.skuCode} @ ${item.warehouseCode}` : ''}`}</title>
      <nav aria-label="Vị trí" className="text-sm text-muted">
        <Link to="/stock" className="hover:text-primary-hover hover:underline">
          Tồn kho
        </Link>
        {' / Sổ kho'}
      </nav>
      <h1 className="mt-2 text-2xl font-bold">
        Sổ kho{item ? `: ${item.skuCode} tại ${item.warehouseCode}` : ''}
      </h1>
      {item && (
        <p className="mt-1 text-muted">
          {item.productName} — tồn thực tế {item.onHand}, đã giữ {item.reserved}, khả dụng {item.available}
        </p>
      )}
      {stockItem.isSuccess && item === undefined && (
        <p className="mt-1 text-muted">Kho này chưa có hàng của SKU này.</p>
      )}

      <div className="mt-4">
        {movements.isPending && (
          <p role="status" className="text-muted">
            Đang tải sổ kho…
          </p>
        )}
        {movements.isError && rows.length === 0 && (
          <ErrorMessage error={movements.error} onRetry={() => void movements.refetch()} />
        )}
        {movements.isSuccess && rows.length === 0 && <p className="text-muted">Chưa có biến động nào.</p>}

        {rows.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse bg-white text-left">
              <thead>
                <tr className="border-b border-border">
                  <th scope="col" className="p-2">Thời gian</th>
                  <th scope="col" className="p-2">Loại</th>
                  <th scope="col" className="p-2 text-right">Số lượng</th>
                  <th scope="col" className="p-2 text-right">Tồn sau</th>
                  <th scope="col" className="p-2">Lý do</th>
                  <th scope="col" className="p-2">Người thực hiện</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((movement) => {
                  const delta = Number(movement.quantityDelta)
                  return (
                    <tr key={movement.id} className="border-b border-border">
                      <td className="p-2 whitespace-nowrap">{formatDateTime(movement.createdAt)}</td>
                      <td className="p-2">{movementTypes[movement.type]}</td>
                      <td className={`p-2 text-right font-medium ${delta < 0 ? 'text-danger' : ''}`}>
                        {delta > 0 ? `+${delta}` : delta}
                      </td>
                      <td className="p-2 text-right">{movement.onHandAfter}</td>
                      <td className="p-2">{movement.reason ?? '—'}</td>
                      {/* No name: the author is not an account, i.e. the seed actor. */}
                      <td className="p-2">{movement.createdByName ?? 'Seed'}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}

        {movements.isError && rows.length > 0 && (
          <p role="alert" className="mt-3 text-danger">
            Chưa tải thêm được. Vui lòng thử lại.
          </p>
        )}
        {movements.hasNextPage && (
          <button
            type="button"
            onClick={() => void movements.fetchNextPage()}
            disabled={movements.isFetchingNextPage}
            className="mt-4 rounded-md border border-border bg-white px-4 py-2 hover:border-primary disabled:text-muted"
          >
            {movements.isFetchingNextPage ? 'Đang tải…' : 'Xem thêm'}
          </button>
        )}
      </div>
    </div>
  )
}
