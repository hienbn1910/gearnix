import { useState } from 'react'
import type { Product, Sku } from '../catalog/products'
import { formatVnd } from '../lib/money'
import { SkuForm } from './SkuForm'

type Props = {
  product: Product
  onNotice: (message: string) => void
}

/** The product's SKUs, active or not, with a form to add or edit one. */
export function SkuSection({ product, onNotice }: Props) {
  const [editing, setEditing] = useState<Sku>()

  return (
    <section aria-labelledby="skus-heading" className="mt-8">
      <h2 id="skus-heading" className="text-lg font-semibold">
        SKU ({product.skus.length})
      </h2>

      {product.skus.length === 0 ? (
        <p className="mt-2 text-muted">Chưa có SKU nào. Sản phẩm chỉ hiện trên storefront khi có ít nhất một SKU đang bán.</p>
      ) : (
        <div className="mt-2 overflow-x-auto">
          <table className="w-full border-collapse bg-white text-left">
            <thead>
              <tr className="border-b border-border">
                <th scope="col" className="p-2">Mã</th>
                <th scope="col" className="p-2">Phiên bản</th>
                <th scope="col" className="p-2 text-right">Giá</th>
                <th scope="col" className="p-2">Thuộc tính</th>
                <th scope="col" className="p-2">Trạng thái</th>
                <th scope="col" className="p-2"><span className="sr-only">Thao tác</span></th>
              </tr>
            </thead>
            <tbody>
              {product.skus.map((sku) => (
                <tr key={sku.id} className="border-b border-border">
                  <td className="p-2 font-mono text-sm">{sku.skuCode}</td>
                  <td className="p-2">{sku.variantName}</td>
                  <td className="p-2 text-right whitespace-nowrap">{formatVnd(sku.price)}</td>
                  <td className="p-2 text-sm">
                    {Object.entries(sku.attributes)
                      .map(([name, value]) => `${name}: ${value}`)
                      .join(', ') || '—'}
                  </td>
                  <td className="p-2">{sku.isActive ? 'Đang bán' : 'Ngừng bán'}</td>
                  <td className="p-2 text-right">
                    <button type="button" onClick={() => setEditing(sku)} className="text-primary underline hover:text-primary-hover">
                      Sửa<span className="sr-only"> SKU {sku.skuCode}</span>
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <div className="mt-4">
        <SkuForm
          key={editing?.id ?? 'new'}
          productId={product.id}
          sku={editing}
          onDone={(message) => {
            setEditing(undefined)
            onNotice(message)
          }}
          onCancel={() => setEditing(undefined)}
        />
      </div>
    </section>
  )
}
