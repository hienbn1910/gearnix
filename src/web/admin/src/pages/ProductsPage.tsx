import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { type FormEvent, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { apiFetch, type components } from '../api/client'
import { useAdminCategories } from '../catalog/categories'
import { CategorySelect } from '../components/CategorySelect'
import { ErrorMessage } from '../components/ErrorMessage'
import { FormField } from '../components/FormField'
import { formatVnd } from '../lib/money'
import {
  type ActiveFilter,
  type ProductListFilters,
  productPageSize,
  readListFilters,
  searchMaxLength,
  toAdminApiQuery,
  writeListFilters,
} from '../lib/productListFilters'

type ProductListResponse = components['schemas']['PagedResponseOfProductListItem']

export function ProductsPage() {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const filters = readListFilters(searchParams)
  const categories = useAdminCategories()

  const products = useQuery({
    queryKey: ['admin', 'products', filters],
    queryFn: ({ signal }) => apiFetch<ProductListResponse>(`/api/admin/products?${toAdminApiQuery(filters)}`, { signal }),
    placeholderData: keepPreviousData,
  })

  // Any filter change goes back to page 1.
  const apply = (changes: Partial<ProductListFilters>) =>
    void navigate({ search: writeListFilters({ ...filters, ...changes, page: changes.page ?? 1 }) })

  const categoryName = new Map((categories.data?.items ?? []).map((category) => [category.id, category.name]))
  const totalPages = products.data ? Math.ceil(Number(products.data.totalCount) / productPageSize) : 0

  return (
    <div>
      <title>Gearnix Admin — Sản phẩm</title>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-bold">Sản phẩm</h1>
        <Link to="/products/new" className="rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover">
          Thêm sản phẩm
        </Link>
      </div>

      <div className="mt-4 grid gap-3 sm:grid-cols-[2fr_1fr_1fr] sm:items-start">
        {/* The key resets the search box when the address changes (Back, a link). */}
        <SearchForm key={filters.q ?? ''} initial={filters.q ?? ''} onSearch={(q) => apply({ q })} />
        <CategorySelect
          id="categoryFilter"
          label="Danh mục"
          categories={categories.data?.items ?? []}
          emptyLabel="Tất cả"
          value={filters.categoryId ?? ''}
          onChange={(e) => apply({ categoryId: e.target.value || undefined })}
        />
        <div>
          <label htmlFor="activeFilter" className="block text-sm font-medium">
            Trạng thái
          </label>
          <select
            id="activeFilter"
            value={filters.active}
            onChange={(e) => apply({ active: e.target.value as ActiveFilter })}
            className="mt-1 w-full rounded-md border border-border bg-white px-3 py-2"
          >
            <option value="all">Tất cả</option>
            <option value="active">Đang bán</option>
            <option value="inactive">Ngừng bán</option>
          </select>
        </div>
      </div>

      <div className="mt-4">
        {products.isPending && (
          <p role="status" className="text-muted">
            Đang tải sản phẩm…
          </p>
        )}
        {products.isError && <ErrorMessage error={products.error} onRetry={() => void products.refetch()} />}
        {products.isSuccess && products.data.items.length === 0 && (
          <p className="text-muted">
            {Number(products.data.totalCount) === 0 ? 'Không có sản phẩm phù hợp.' : 'Trang này không có sản phẩm.'}
          </p>
        )}

        {products.isSuccess && products.data.items.length > 0 && (
          <>
            <p className="text-sm text-muted" aria-live="polite">
              {products.isPlaceholderData ? 'Đang tải…' : `${products.data.totalCount} sản phẩm`}
            </p>
            <div className="mt-2 overflow-x-auto">
              <table className="w-full border-collapse bg-white text-left">
                <thead>
                  <tr className="border-b border-border">
                    <th scope="col" className="p-2">Tên</th>
                    <th scope="col" className="p-2">Thương hiệu</th>
                    <th scope="col" className="p-2">Danh mục</th>
                    <th scope="col" className="p-2 text-right">Giá thấp nhất</th>
                    <th scope="col" className="p-2 text-right">SKU</th>
                    <th scope="col" className="p-2">Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {products.data.items.map((product) => (
                    <tr key={product.id} className="border-b border-border">
                      <td className="p-2">
                        <Link to={`/products/${product.id}`} className="text-primary underline hover:text-primary-hover">
                          {product.name}
                        </Link>
                      </td>
                      <td className="p-2">{product.brand}</td>
                      <td className="p-2">{categoryName.get(product.categoryId) ?? '—'}</td>
                      <td className="p-2 text-right whitespace-nowrap">
                        {product.minPrice === null ? '—' : formatVnd(product.minPrice)}
                      </td>
                      <td className="p-2 text-right">{product.skuCount}</td>
                      <td className="p-2">{product.isActive ? 'Đang bán' : 'Ngừng bán'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}

        {products.isSuccess && (totalPages > 1 || filters.page > 1) && (
          <nav aria-label="Phân trang" className="mt-4 flex flex-wrap items-center gap-3">
            <button
              type="button"
              disabled={filters.page <= 1}
              onClick={() => apply({ page: filters.page - 1 })}
              className="rounded-md border border-border bg-white px-4 py-2 hover:border-primary disabled:text-muted disabled:hover:border-border"
            >
              Trang trước
            </button>
            <span>
              Trang {filters.page} / {Math.max(totalPages, 1)}
            </span>
            <button
              type="button"
              disabled={filters.page >= totalPages}
              onClick={() => apply({ page: filters.page + 1 })}
              className="rounded-md border border-border bg-white px-4 py-2 hover:border-primary disabled:text-muted disabled:hover:border-border"
            >
              Trang sau
            </button>
          </nav>
        )}
      </div>
    </div>
  )
}

type SearchFormProps = {
  initial: string
  onSearch: (q: string | undefined) => void
}

function SearchForm({ initial, onSearch }: SearchFormProps) {
  const [q, setQ] = useState(initial)
  const [error, setError] = useState<string>()

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const trimmed = q.trim()
    if (trimmed.length > searchMaxLength) {
      setError(`Tối đa ${searchMaxLength} ký tự.`)
      return
    }
    setError(undefined)
    onSearch(trimmed === '' ? undefined : trimmed)
  }

  return (
    <form role="search" onSubmit={submit} noValidate className="flex items-start gap-2">
      <FormField
        id="q"
        label="Tìm theo tên"
        type="search"
        value={q}
        onChange={(e) => setQ(e.target.value)}
        error={error}
        className="flex-1"
      />
      <button type="submit" className="mt-6 rounded-md bg-primary px-4 py-2 font-medium text-white hover:bg-primary-hover">
        Tìm
      </button>
    </form>
  )
}
