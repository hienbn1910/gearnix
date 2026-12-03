import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { apiFetch, type components } from '../api/client'
import { ErrorMessage } from '../components/ErrorMessage'
import { Pagination } from '../components/Pagination'
import { SkuPicker } from '../components/SkuPicker'
import { WarehouseSelect } from '../components/WarehouseSelect'
import {
  type StockFilters,
  ledgerPath,
  readStockFilters,
  stockPageSize,
  toStockApiQuery,
  writeStockFilters,
} from '../inventory/stockFilters'
import { skuLabel } from '../inventory/skus'
import { useAllWarehouses } from '../inventory/warehouses'

type StockOverviewResponse = components['schemas']['PagedResponseOfStockOverviewItem']

/**
 * The stock overview (Warehouse staff and Admins): exact quantities per SKU and warehouse, least available first
 * (Workflow.md §12.2, GLOSSARY: Stock overview, Low-stock item).
 */
export function StockPage() {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const filters = readStockFilters(searchParams)
  const warehouses = useAllWarehouses()

  const stock = useQuery({
    queryKey: ['admin', 'stock', filters],
    queryFn: ({ signal }) => apiFetch<StockOverviewResponse>(`/api/admin/stock?${toStockApiQuery(filters)}`, { signal }),
    placeholderData: keepPreviousData,
  })

  // Any filter change goes back to page 1.
  const apply = (changes: Partial<StockFilters>) =>
    void navigate({ search: writeStockFilters({ ...filters, ...changes, page: changes.page ?? 1 }) })

  const totalPages = stock.data ? Math.ceil(Number(stock.data.totalCount) / stockPageSize) : 0
  // The address holds only the SKU id; its name is read from the rows it filters (all rows are that SKU).
  const filteredSku = stock.data?.items.find((item) => item.skuId === filters.skuId)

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
              : { skuId: filters.skuId, label: filteredSku ? skuLabel(filteredSku) : 'SKU đã chọn' }
          }
          onChange={(sku) => apply({ skuId: sku?.skuId })}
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
