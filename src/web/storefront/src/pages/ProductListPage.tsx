import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { apiFetch, type components } from '../api/client'
import { CategoryMenu } from '../components/CategoryMenu'
import { ErrorMessage } from '../components/ErrorMessage'
import { Pagination } from '../components/Pagination'
import { ProductCard } from '../components/ProductCard'
import { pageSize, readFilters, toApiQuery } from '../lib/productFilters'

type ProductPage = components['schemas']['PagedResponseOfStorefrontProductListItem']

export function ProductListPage() {
  const [searchParams] = useSearchParams()
  const filters = readFilters(searchParams)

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
        <h1 id="products-heading" className="text-2xl font-bold">
          Sản phẩm
        </h1>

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

        {products.isSuccess && products.data.items.length === 0 && (
          <div className="mt-4 text-muted">
            <p>Không có sản phẩm phù hợp.</p>
            <Link to="/" className="mt-2 inline-block text-primary underline hover:text-primary-hover">
              Xem tất cả sản phẩm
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

        {products.isSuccess && <Pagination filters={filters} totalPages={totalPages} />}
      </section>
    </div>
  )
}
