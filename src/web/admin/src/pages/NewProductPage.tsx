import { Link, useNavigate } from 'react-router'
import { ProductForm } from '../components/ProductForm'

export function NewProductPage() {
  const navigate = useNavigate()
  return (
    <div>
      <title>Gearnix Admin — Thêm sản phẩm</title>
      <Link to="/products" className="text-sm text-primary underline hover:text-primary-hover">
        ← Sản phẩm
      </Link>
      <h1 className="mt-2 text-2xl font-bold">Thêm sản phẩm</h1>
      <p className="mt-1 text-muted">Tạo sản phẩm trước, rồi thêm SKU ở trang sản phẩm.</p>
      <div className="mt-4">
        <ProductForm
          product={undefined}
          onSaved={(product) => void navigate(`/products/${product.id}`, { replace: true, state: { created: true } })}
        />
      </div>
    </div>
  )
}
