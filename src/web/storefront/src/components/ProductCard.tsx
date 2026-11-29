import { Link } from 'react-router'
import type { components } from '../api/client'
import { formatVnd } from '../lib/money'

type Props = {
  product: components['schemas']['StorefrontProductListItem']
}

export function ProductCard({ product }: Props) {
  return (
    <li className="rounded-md border border-border bg-white p-4">
      <p className="text-sm text-muted">{product.brand}</p>
      <h2 className="mt-1 font-semibold">
        <Link to={`/products/${encodeURIComponent(product.slug)}`} className="hover:text-primary-hover hover:underline">
          {product.name}
        </Link>
      </h2>
      <p className="mt-2 font-semibold text-primary">Từ {formatVnd(product.minPrice)}</p>
    </li>
  )
}
