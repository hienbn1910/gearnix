import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { apiFetch, type components } from '../api/client'
import { CategoryMenu } from '../components/CategoryMenu'
import { ErrorMessage } from '../components/ErrorMessage'
import { FilterForm } from '../components/FilterForm'
import { Pagination } from '../components/Pagination'
import { ProductCard } from '../components/ProductCard'
import { pageSize } from '../lib/paging'
import { type FilterValues, type ProductSort, readFilters, sortOptions, toApiQuery, writeFilters } from '../lib/productFilters'

type ProductPage = components['schemas']['PagedResponseOfStorefrontProductListItem']

export function ProductListPage() {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const filters = readFilters(searchParams)

  // Changing a filter or the sort always goes back to page 1.
  const applyFilters = ({ brand, minPrice, maxPrice }: FilterValues) =>
    void navigate({ search: writeFilters({ ...filters, brand, minPrice, maxPrice, page: 1 }) })
  const applySort = (sort: ProductSort) => void navigate({ search: writeFilters({ ...filters, sort, page: 1 }) })

  const products = useQuery({
    queryKey: ['products', filters],
    queryFn: ({ signal }) => apiFetch<ProductPage>(`/api/products?${toApiQuery(filters)}`, { signal }),
    placeholderData: keepPreviousData, // keep showing the old page while the next one loads
  })

  const totalPages = products.data ? Math.ceil(Number(products.data.totalCount) / pageSize) : 0

  return (
    <div className="grid gap-6 md:grid-cols-[14rem_1fr]">
      <title>Gearnix — Sản phẩm</title>
      <aside>
        <CategoryMenu filters={filters} />
      </aside>

      <section aria-labelledby="products-heading" className="min-w-0">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <h1 id="products-heading" className="text-2xl font-bold">
            Sản phẩm
          </h1>
          <div>
            <label htmlFor="sort" className="mr-2 text-sm font-medium">
              Sắp xếp
            </label>
            <select
              id="sort"
              value={filters.sort}
              onChange={(e) => applySort(e.target.value as ProductSort)}
              className="rounded-md border border-border bg-white px-3 py-2"
            >
              {sortOptions.map((option) => (
                <option key={option.value} value={option.value}>
                  {option.label}
                </option>
              ))}
            </select>
          </div>
        </div>

        <div className="mt-4">
          {/* The key resets the form when the address changes (Back, "Xóa bộ lọc", a shared link). */}
          <FilterForm
            key={`${filters.brand ?? ''}|${filters.minPrice ?? ''}|${filters.maxPrice ?? ''}`}
            initial={{ brand: filters.brand, minPrice: filters.minPrice, maxPrice: filters.maxPrice }}
            onApply={applyFilters}
          />
        </div>

        {products.isPending && (
          <p role="status" className="mt-4 text-muted">
            Đang tải sản phẩm…
          </p>
        )}

        {products.isError && (
          <div className="mt-4">
            <ErrorMessage error={products.error} onRetry={() => void products.refetch()} />
          </div>
        )}

        {products.isSuccess && products.data.items.length === 0 && Number(products.data.totalCount) === 0 && (
          <div className="mt-4 text-muted">
            <p>Không có sản phẩm phù hợp.</p>
            <Link to="/" className="mt-2 inline-block text-primary underline hover:text-primary-hover">
              Xem tất cả sản phẩm
            </Link>
          </div>
        )}

        {/* A page past the last one, e.g. from an old link after products were withdrawn. */}
        {products.isSuccess && products.data.items.length === 0 && Number(products.data.totalCount) > 0 && (
          <div className="mt-4 text-muted">
            <p>Trang này không có sản phẩm.</p>
            <Link
              to={{ search: writeFilters({ ...filters, page: 1 }) }}
              className="mt-2 inline-block text-primary underline hover:text-primary-hover"
            >
              Về trang đầu
            </Link>
          </div>
        )}

        {products.isSuccess && products.data.items.length > 0 && (
          <>
            <p className="mt-2 text-sm text-muted" aria-live="polite">
              {products.isPlaceholderData ? 'Đang tải…' : `${products.data.totalCount} sản phẩm`}
            </p>
            <ul className="mt-4 grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
              {products.data.items.map((product) => (
                <ProductCard key={product.id} product={product} />
              ))}
            </ul>
          </>
        )}

        {products.isSuccess && (
          <Pagination
            page={filters.page}
            totalPages={totalPages}
            searchFor={(page) => writeFilters({ ...filters, page })}
          />
        )}
      </section>
    </div>
  )
}
