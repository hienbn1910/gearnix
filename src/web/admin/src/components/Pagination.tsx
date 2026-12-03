type Props = {
  page: number
  totalPages: number
  onPage: (page: number) => void
}

/** Previous / next page buttons for a page-based list (Workflow.md §9). Hidden when everything fits on one page. */
export function Pagination({ page, totalPages, onPage }: Props) {
  if (totalPages <= 1 && page <= 1) return null

  const buttonClass =
    'rounded-md border border-border bg-white px-4 py-2 hover:border-primary disabled:text-muted disabled:hover:border-border'
  return (
    <nav aria-label="Phân trang" className="mt-4 flex flex-wrap items-center gap-3">
      <button type="button" disabled={page <= 1} onClick={() => onPage(page - 1)} className={buttonClass}>
        Trang trước
      </button>
      <span>
        Trang {page} / {Math.max(totalPages, 1)}
      </span>
      <button type="button" disabled={page >= totalPages} onClick={() => onPage(page + 1)} className={buttonClass}>
        Trang sau
      </button>
    </nav>
  )
}
