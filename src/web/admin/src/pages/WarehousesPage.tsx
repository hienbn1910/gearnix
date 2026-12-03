import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { apiFetch, type components } from '../api/client'
import { ErrorMessage } from '../components/ErrorMessage'
import { Pagination } from '../components/Pagination'
import { WarehouseForm } from '../components/WarehouseForm'
import { type Warehouse, adminWarehousesKey } from '../inventory/warehouses'

type WarehouseListResponse = components['schemas']['PagedResponseOfWarehouseResponse']

const pageSize = 20

/** Warehouses (Admin): list, create and edit (Workflow.md §12.2). Warehouses are never deleted, only deactivated. */
export function WarehousesPage() {
  const [page, setPage] = useState(1)
  // undefined: no form; 'new': the create form; a warehouse: its edit form.
  const [editing, setEditing] = useState<Warehouse | 'new'>()
  const [notice, setNotice] = useState<string>()

  const warehouses = useQuery({
    queryKey: [...adminWarehousesKey, 'page', page],
    queryFn: ({ signal }) =>
      apiFetch<WarehouseListResponse>(`/api/admin/warehouses?page=${page}&pageSize=${pageSize}`, { signal }),
    placeholderData: keepPreviousData,
  })
  const totalPages = warehouses.data ? Math.ceil(Number(warehouses.data.totalCount) / pageSize) : 0

  const open = (target: Warehouse | 'new') => {
    setNotice(undefined)
    setEditing(target)
  }

  return (
    <div>
      <title>Gearnix Admin — Kho</title>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-bold">Kho</h1>
        <button
          type="button"
          onClick={() => open('new')}
          className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover"
        >
          Thêm kho
        </button>
      </div>

      {notice && (
        <p role="status" className="mt-3 text-primary">
          {notice}
        </p>
      )}

      {editing !== undefined && (
        <div className="mt-4">
          <WarehouseForm
            key={editing === 'new' ? 'new' : editing.id}
            warehouse={editing === 'new' ? undefined : editing}
            onDone={(message) => {
              setEditing(undefined)
              setNotice(message)
            }}
            onCancel={() => setEditing(undefined)}
          />
        </div>
      )}

      <div className="mt-4">
        {warehouses.isPending && (
          <p role="status" className="text-muted">
            Đang tải danh sách kho…
          </p>
        )}
        {warehouses.isError && <ErrorMessage error={warehouses.error} onRetry={() => void warehouses.refetch()} />}
        {warehouses.isSuccess && warehouses.data.items.length === 0 && <p className="text-muted">Chưa có kho nào.</p>}
        {warehouses.isSuccess && warehouses.data.items.length > 0 && (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse bg-white text-left">
              <thead>
                <tr className="border-b border-border">
                  <th scope="col" className="p-2">Mã</th>
                  <th scope="col" className="p-2">Tên</th>
                  <th scope="col" className="p-2">Thành phố</th>
                  <th scope="col" className="p-2">Trạng thái</th>
                  <th scope="col" className="p-2">
                    <span className="sr-only">Thao tác</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {warehouses.data.items.map((warehouse) => (
                  <tr key={warehouse.id} className="border-b border-border">
                    <td className="p-2 font-medium">{warehouse.code}</td>
                    <td className="p-2">{warehouse.name}</td>
                    <td className="p-2">{warehouse.city}</td>
                    <td className="p-2">{warehouse.isActive ? 'Đang hoạt động' : 'Ngừng hoạt động'}</td>
                    <td className="p-2 text-right">
                      <button
                        type="button"
                        onClick={() => open(warehouse)}
                        className="text-primary underline hover:text-primary-hover"
                        aria-label={`Sửa kho ${warehouse.code}`}
                      >
                        Sửa
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        {warehouses.isSuccess && <Pagination page={page} totalPages={totalPages} onPage={setPage} />}
      </div>
    </div>
  )
}
