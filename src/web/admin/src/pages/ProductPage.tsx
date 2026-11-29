import { useState } from 'react'
import { Link, useLocation, useParams } from 'react-router'
import { ApiError } from '../api/client'
import { useAdminProduct } from '../catalog/products'
import { ErrorMessage } from '../components/ErrorMessage'
import { ProductForm } from '../components/ProductForm'
import { SkuSection } from '../components/SkuSection'
import { formatVnd } from '../lib/money'
import { NotFoundPage } from './NotFoundPage'

export function ProductPage() {
  const { id = '' } = useParams()
  const location = useLocation()
  const created = (location.state as { created?: boolean } | null)?.created === true
  const product = useAdminProduct(id)
  const [notice, setNotice] = useState<string | undefined>(created ? 'Đã tạo sản phẩm. Hãy thêm SKU bên dưới.' : undefined)
  // Bumped after each product save, so the form reloads from the saved product (SKU changes leave it alone).
  const [formVersion, setFormVersion] = useState(0)

  if (product.isPending) {
    return (
      <p role="status" className="text-muted">
        Đang tải sản phẩm…
      </p>
    )
  }
  if (product.isError && product.error instanceof ApiError && product.error.status === 404) {
    return <NotFoundPage />
  }
  if (product.isError) return <ErrorMessage error={product.error} onRetry={() => void product.refetch()} />

  const data = product.data
  return (
    <div>
      <title>{`Gearnix Admin — ${data.name}`}</title>
      <Link to="/products" className="text-sm text-primary underline hover:text-primary-hover">
        ← Sản phẩm
      </Link>
      <h1 className="mt-2 text-2xl font-bold">{data.name}</h1>
      <dl className="mt-2 flex flex-wrap gap-x-6 gap-y-1 text-sm">
        <div className="flex gap-1">
          <dt className="text-muted">Giá thấp nhất:</dt>
          <dd>{data.minPrice === null ? 'chưa có SKU đang bán' : formatVnd(data.minPrice)}</dd>
        </div>
        <div className="flex gap-1">
          <dt className="text-muted">Trạng thái:</dt>
          <dd>{data.isActive ? 'Đang bán' : 'Ngừng bán'}</dd>
        </div>
        <div className="flex gap-1">
          <dt className="text-muted">Slug:</dt>
          <dd className="break-all">{data.slug}</dd>
        </div>
      </dl>

      {notice && (
        <p role="status" className="mt-4 rounded-md border border-primary bg-white p-3 text-primary">
          {notice}
        </p>
      )}

      <section aria-labelledby="product-heading" className="mt-6">
        <h2 id="product-heading" className="text-lg font-semibold">
          Thông tin sản phẩm
        </h2>
        <div className="mt-2">
          <ProductForm
            key={`${data.id}-${formVersion}`}
            product={data}
            onSaved={() => {
              setFormVersion((version) => version + 1)
              setNotice('Đã lưu sản phẩm.')
            }}
          />
        </div>
      </section>

      <SkuSection key={data.id} product={data} onNotice={setNotice} />
    </div>
  )
}
