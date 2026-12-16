import { Link } from 'react-router'

type Props = {
  page: number
  totalPages: number
  /** The query string of another page, keeping the list's filters. */
  searchFor: (page: number) => string
}

export function Pagination({ page, totalPages, searchFor }: Props) {
  if (totalPages <= 1 && page === 1) return null

  const linkClass = 'rounded-md border border-border bg-white px-4 py-2 hover:border-primary hover:text-primary-hover'
  const disabledClass = 'rounded-md border border-border px-4 py-2 text-muted'

  return (
    <nav aria-label="Phân trang" className="mt-6 flex flex-wrap items-center gap-3">
      {page > 1 ? (
        <Link to={{ search: searchFor(page - 1) }} className={linkClass}>
          Trang trước
        </Link>
      ) : (
        <span className={disabledClass} aria-disabled="true">
          Trang trước
        </span>
      )}
      <span>
        Trang {page} / {Math.max(totalPages, 1)}
      </span>
      {page < totalPages ? (
        <Link to={{ search: searchFor(page + 1) }} className={linkClass}>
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
