import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router'
import { apiFetch } from '../api/client'
import { Roles } from '../auth/roles'
import { useCurrentUser } from '../auth/useCurrentUser'
import { ErrorMessage } from '../components/ErrorMessage'
import { Pagination } from '../components/Pagination'
import { SkuPicker } from '../components/SkuPicker'
import { WarehouseSelect } from '../components/WarehouseSelect'
import {
  type StockFilters,
  type StockOverviewResponse,
  adjustmentPath,
  ledgerPath,
  readStockFilters,
  stockKeys,
  stockPageSize,
  toStockApiQuery,
  writeStockFilters,
} from '../inventory/stockFilters'
import { skuLabel } from '../inventory/skus'
import { useAllWarehouses } from '../inventory/warehouses'

/**
 * The stock overview (Warehouse staff and Admins): exact quantities per SKU and warehouse, least available first
 * (Workflow.md §12.2, GLOSSARY: Stock overview, Low-stock item).
 */
export function StockPage() {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const location = useLocation()
  const filters = readStockFilters(searchParams)
  const warehouses = useAllWarehouses()
  // Only Admins adjust stock (separation of duties); the API checks it again.
  const isAdmin = useCurrentUser().data?.role === Roles.admin

  const stock = useQuery({
    queryKey: stockKeys.overview(filters),
    queryFn: ({ signal }) => apiFetch<StockOverviewResponse>(`/api/admin/stock?${toStockApiQuery(filters)}`, { signal }),
    placeholderData: keepPreviousData,
  })

  // Any filter change goes back to page 1. The chosen SKU's label travels in the navigation state, because the
  // address holds only its id; it is kept while other filters change.
  const pickedLabel = (location.state as { skuLabel?: string } | null)?.skuLabel
  const apply = (changes: Partial<StockFilters>, skuLabelForState = pickedLabel) =>
    void navigate(
      { search: writeStockFilters({ ...filters, ...changes, page: changes.page ?? 1 }) },
      { state: { skuLabel: skuLabelForState } },
    )

  const totalPages = stock.data ? Math.ceil(Number(stock.data.totalCount) / stockPageSize) : 0
  // After a reload the label is gone; the rows it filters then name the SKU (all rows are that SKU).
  const filteredSku = stock.data?.items.find((item) => item.skuId === filters.skuId)
  const filterLabel = pickedLabel ?? (filteredSku ? skuLabel(filteredSku) : 'SKU đã chọn')

  return (
    <div>
      <title>Gearnix Admin — Tồn kho</title>
      <h1 className="text-2xl font-bold">Tồn kho</h1>

      <div className="mt-4 grid gap-3 sm:grid-cols-[1fr_2fr_auto] sm:items-end">
        <WarehouseSelect
          id="warehouseFilter"
          label="Kho"
          warehouses={warehouses.data?.items ?? []}
          emptyLabel="Tất cả kho"
          value={filters.warehouseId ?? ''}
          onChange={(e) => apply({ warehouseId: e.target.value || undefined })}
        />
        <SkuPicker
          id="skuFilter"
          label="SKU"
          value={
            filters.skuId === undefined
              ? undefined
              : { skuId: filters.skuId, label: filterLabel }
          }
          onChange={(sku) => apply({ skuId: sku?.skuId }, sku ? skuLabel(sku) : undefined)}
        />
        <label className="flex items-center gap-2 py-2">
          <input type="checkbox" checked={filters.lowStock} onChange={(e) => apply({ lowStock: e.target.checked })} />
          Chỉ hàng sắp hết (≤ 5)
        </label>
      </div>

      <div className="mt-4">
        {stock.isPending && (
          <p role="status" className="text-muted">
            Đang tải tồn kho…
          </p>
        )}
        {stock.isError && <ErrorMessage error={stock.error} onRetry={() => void stock.refetch()} />}
        {stock.isSuccess && stock.data.items.length === 0 && (
          <p className="text-muted">
            {Number(stock.data.totalCount) === 0 ? 'Không có hàng phù hợp.' : 'Trang này không có hàng.'}
          </p>
        )}

        {stock.isSuccess && stock.data.items.length > 0 && (
          <>
            <p className="text-sm text-muted" aria-live="polite">
              {stock.isPlaceholderData ? 'Đang tải…' : `${stock.data.totalCount} dòng tồn kho`}
            </p>
            <div className="mt-2 overflow-x-auto">
              <table className="w-full border-collapse bg-white text-left">
                <thead>
                  <tr className="border-b border-border">
                    <th scope="col" className="p-2">SKU</th>
                    <th scope="col" className="p-2">Sản phẩm</th>
                    <th scope="col" className="p-2">Kho</th>
                    <th scope="col" className="p-2 text-right">Tồn thực tế</th>
                    <th scope="col" className="p-2 text-right">Đã giữ</th>
                    <th scope="col" className="p-2 text-right">Khả dụng</th>
                    <th scope="col" className="p-2">
                      <span className="sr-only">Thao tác</span>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {stock.data.items.map((item) => (
                    <tr key={`${item.skuId}-${item.warehouseId}`} className="border-b border-border">
                      <td className="p-2 font-medium">{item.skuCode}</td>
                      <td className="p-2">{item.productName}</td>
                      <td className="p-2 whitespace-nowrap">
                        {item.warehouseCode}
                        {!item.warehouseIsActive && <span className="ml-1 text-sm text-muted">(ngừng hoạt động)</span>}
                      </td>
                      <td className="p-2 text-right">{item.onHand}</td>
                      <td className="p-2 text-right">{item.reserved}</td>
                      <td className="p-2 text-right font-semibold">{item.available}</td>
                      <td className="p-2 text-right whitespace-nowrap">
                        <Link
                          to={ledgerPath(item.skuId, item.warehouseId)}
                          className="text-primary underline hover:text-primary-hover"
                          aria-label={`Sổ kho của ${item.skuCode} tại ${item.warehouseCode}`}
                        >
                          Sổ kho
                        </Link>
                        {isAdmin && (
                          <Link
                            to={adjustmentPath(item.skuId, item.warehouseId)}
                            className="ml-3 text-primary underline hover:text-primary-hover"
                            aria-label={`Điều chỉnh ${item.skuCode} tại ${item.warehouseCode}`}
                          >
                            Điều chỉnh
                          </Link>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}

        {stock.isSuccess && <Pagination page={filters.page} totalPages={totalPages} onPage={(page) => apply({ page })} />}
      </div>
    </div>
  )
}
