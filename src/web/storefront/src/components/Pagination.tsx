import { Link } from 'react-router'
import { type ProductFilters, writeFilters } from '../lib/productFilters'

type Props = {
  filters: ProductFilters
  totalPages: number
}

export function Pagination({ filters, totalPages }: Props) {
  if (totalPages <= 1 && filters.page === 1) return null

  const linkClass = 'rounded-md border border-border bg-white px-4 py-2 hover:border-primary hover:text-primary-hover'
  const disabledClass = 'rounded-md border border-border px-4 py-2 text-muted'

  return (
    <nav aria-label="Phân trang" className="mt-6 flex flex-wrap items-center gap-3">
      {filters.page > 1 ? (
        <Link to={{ search: writeFilters({ ...filters, page: filters.page - 1 }) }} className={linkClass}>
          Trang trước
        </Link>
      ) : (
        <span className={disabledClass} aria-disabled="true">
          Trang trước
        </span>
      )}
      <span>
        Trang {filters.page} / {Math.max(totalPages, 1)}
      </span>
      {filters.page < totalPages ? (
        <Link to={{ search: writeFilters({ ...filters, page: filters.page + 1 }) }} className={linkClass}>
          Trang sau
        </Link>
      ) : (
        <span className={disabledClass} aria-disabled="true">
          Trang sau
        </span>
      )}
    </nav>
  )
}
