import { Link } from 'react-router'

type Props = {
  title?: string
  text?: string
}

export function NotFoundPage({ title = 'Không tìm thấy trang', text = 'Trang bạn tìm không tồn tại.' }: Props) {
  return (
    <div>
      <title>{`Gearnix — ${title}`}</title>
      <h1 className="text-2xl font-bold">{title}</h1>
      <p className="mt-2 text-muted">{text}</p>
      <Link to="/" className="mt-4 inline-block text-primary underline hover:text-primary-hover">
        Về trang chủ
      </Link>
    </div>
  )
}
