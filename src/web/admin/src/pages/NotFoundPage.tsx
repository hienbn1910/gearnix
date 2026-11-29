import { Link } from 'react-router'

export function NotFoundPage() {
  return (
    <div>
      <h1 className="text-2xl font-bold">Không tìm thấy trang</h1>
      <p className="mt-2 text-muted">Trang bạn tìm không tồn tại.</p>
      <Link to="/" className="mt-4 inline-block text-primary underline hover:text-primary-hover">
        Về trang chủ
      </Link>
    </div>
  )
}
