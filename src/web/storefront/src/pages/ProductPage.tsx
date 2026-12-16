import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router'
import { ApiError, apiFetch, type components } from '../api/client'
import { AddToCart } from '../cart/AddToCart'
import { ErrorMessage } from '../components/ErrorMessage'
import { StockStatusBadge } from '../components/StockStatusBadge'
import { skuPath } from '../lib/skuPath'
import { formatVnd } from '../lib/money'
import { defaultSort, writeFilters } from '../lib/productFilters'
import { NotFoundPage } from './NotFoundPage'

type Product = components['schemas']['StorefrontProduct']
type ProductStockStatus = components['schemas']['ProductStockStatus']

export function ProductPage() {
  const { slug = '' } = useParams()
  const product = useQuery({
    queryKey: ['product', slug],
    queryFn: ({ signal }) => apiFetch<Product>(`/api/products/${encodeURIComponent(slug)}`, { signal }),
  })

  if (product.isPending) {
    return (
      <p role="status" className="text-muted">
        Đang tải sản phẩm…
      </p>
    )
  }

  // A hidden or unknown product answers 404, as if it did not exist (Glossary: Visible product).
  if (product.isError && product.error instanceof ApiError && product.error.status === 404) {
    return <NotFoundPage title="Không tìm thấy sản phẩm" text="Sản phẩm này không tồn tại hoặc đã ngừng bán." />
  }

  if (product.isError) {
    return <ErrorMessage error={product.error} onRetry={() => void product.refetch()} />
  }

  // The key resets the selected SKU when another product opens.
  return <ProductDetails key={product.data.id} product={product.data} />
}

function ProductDetails({ product }: { product: Product }) {
  // The address names a SKU when the customer comes back from sign-in or from the cart. Otherwise, or when that SKU is
  // gone, the first one is selected: the API lists active SKUs cheapest first.
  const [searchParams] = useSearchParams()
  const [selectedSkuId, setSelectedSkuId] = useState(searchParams.get('sku') ?? product.skus[0]?.id)
  const selectedSku = product.skus.find((sku) => sku.id === selectedSkuId) ?? product.skus[0]
  const specs = Object.entries(product.specs as Record<string, unknown>)

  return (
    <article>
      <title>{`Gearnix — ${product.name}`}</title>
      <nav aria-label="Vị trí" className="text-sm text-muted">
        <Link to="/" className="hover:text-primary-hover hover:underline">
          Sản phẩm
        </Link>
        {' / '}
        <Link
          to={{ pathname: '/', search: writeFilters({ categoryId: product.category.id, sort: defaultSort, page: 1 }) }}
          className="hover:text-primary-hover hover:underline"
        >
          {product.category.name}
        </Link>
      </nav>

      <p className="mt-4 text-muted">{product.brand}</p>
      <h1 className="text-2xl font-bold">{product.name}</h1>

      {selectedSku === undefined ? (
        <p className="mt-4 text-muted">Sản phẩm chưa có phiên bản để bán.</p>
      ) : (
        <div className="mt-4">
          <p className="text-2xl font-bold text-primary" aria-live="polite">
            {formatVnd(selectedSku.price)}
          </p>
          <SelectedSkuStockStatus slug={product.slug} skuId={selectedSku.id} />

          <fieldset className="mt-4">
            <legend className="font-medium">Phiên bản</legend>
            <div className="mt-2 flex flex-wrap gap-2">
              {product.skus.map((sku) => (
                <label
                  key={sku.id}
                  className={`cursor-pointer rounded-md border px-4 py-2 has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-focus ${
                    sku.id === selectedSku.id ? 'border-primary bg-white font-semibold text-primary' : 'border-border bg-white'
                  }`}
                >
                  <input
                    type="radio"
                    name="sku"
                    value={sku.id}
                    checked={sku.id === selectedSku.id}
                    onChange={() => setSelectedSkuId(sku.id)}
                    className="sr-only"
                  />
                  {sku.variantName}
                </label>
              ))}
            </div>
          </fieldset>

          {Object.keys(selectedSku.attributes).length > 0 && (
            <dl className="mt-3 flex flex-wrap gap-x-6 gap-y-1 text-sm">
              {Object.entries(selectedSku.attributes).map(([name, value]) => (
                <div key={name} className="flex gap-1">
                  <dt className="text-muted">{name}:</dt>
                  <dd>{value}</dd>
                </div>
              ))}
            </dl>
          )}
          <p className="mt-1 text-sm text-muted">Mã: {selectedSku.skuCode}</p>
          {/* The key resets the quantity and the result message when another SKU is selected. */}
          <AddToCart key={selectedSku.id} skuId={selectedSku.id} productPath={skuPath(product.slug, selectedSku.id)} />
        </div>
      )}

      {product.description && (
        <section aria-labelledby="description-heading" className="mt-6">
          <h2 id="description-heading" className="text-lg font-semibold">
            Mô tả
          </h2>
          <p className="mt-2 whitespace-pre-line">{product.description}</p>
        </section>
      )}

      {specs.length > 0 && (
        <section aria-labelledby="specs-heading" className="mt-6">
          <h2 id="specs-heading" className="text-lg font-semibold">
            Thông số kỹ thuật
          </h2>
          <table className="mt-2 w-full max-w-xl border-collapse text-left">
            <tbody>
              {specs.map(([name, value]) => (
                <tr key={name} className="border-b border-border">
                  <th scope="row" className="py-2 pr-4 font-normal text-muted">
                    {name}
                  </th>
                  <td className="py-2 break-words">{formatSpecValue(value)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      )}
    </article>
  )
}

/**
 * The selected SKU's stock status. A request of its own (Workflow.md §12.1), so the product shows at once and a
 * slow or failed stock request never blocks the page. Reused for 10 seconds, then fetched again when needed, and
 * also when the customer comes back to the tab (the server adds its own ≤ 10 s cache in W4-06).
 */
function SelectedSkuStockStatus({ slug, skuId }: { slug: string; skuId: string }) {
  const stockStatus = useQuery({
    queryKey: ['stock-status', slug],
    queryFn: ({ signal }) =>
      apiFetch<ProductStockStatus>(`/api/products/${encodeURIComponent(slug)}/stock-status`, { signal }),
    staleTime: 10_000,
    refetchOnWindowFocus: true,
  })
  const status = stockStatus.data?.items.find((item) => item.skuId === skuId)?.status

  return (
    <div className="mt-2" aria-live="polite">
      {stockStatus.isPending ? (
        <p className="text-sm text-muted">Đang kiểm tra tồn kho…</p>
      ) : status ? (
        // After a failed refetch the last known status stays on screen: it is at most a few seconds old.
        <StockStatusBadge status={status} />
      ) : (
        // A failed first request. (A SKU missing from a successful answer cannot happen: both lists come from the
        // same visible-product rule; it would show the same message rather than a wrong status.)
        <p className="text-sm text-muted">Chưa tải được tình trạng hàng</p>
      )}
    </div>
  )
}

/** Specs keep their JSON type (text, number, yes/no), so each is shown in its own way. */
function formatSpecValue(value: unknown): string {
  if (typeof value === 'boolean') return value ? 'Có' : 'Không'
  if (typeof value === 'number') return value.toLocaleString('vi-VN')
  if (typeof value === 'string') return value
  return JSON.stringify(value)
}
