import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { apiFetch, type components } from '../api/client'
import { errorMessage } from '../lib/messages'
import { type ProductFilters, writeFilters } from '../lib/productFilters'

type CategoryTree = components['schemas']['CategoryTree']

function useCategoryTree() {
  return useQuery({
    queryKey: ['categories'],
    queryFn: ({ signal }) => apiFetch<CategoryTree>('/api/categories', { signal }),
  })
}

type Props = {
  filters: ProductFilters
}

/** The category menu. Choosing a category keeps the other filters and goes back to page 1. */
export function CategoryMenu({ filters }: Props) {
  const categories = useCategoryTree()

  const linkTo = (categoryId: string | undefined) => ({ search: writeFilters({ ...filters, categoryId, page: 1 }) })
  const linkClass = (selected: boolean) =>
    selected ? 'font-semibold text-primary' : 'text-ink hover:text-primary-hover hover:underline'

  return (
    <nav aria-label="Danh mục">
      <h2 className="font-semibold">Danh mục</h2>

      {categories.isPending && (
        <p role="status" className="mt-2 text-muted">
          Đang tải…
        </p>
      )}

      {categories.isError && (
        <p className="mt-2 text-danger">
          {errorMessage(categories.error)}{' '}
          <button type="button" onClick={() => void categories.refetch()} className="text-primary underline">
            Thử lại
          </button>
        </p>
      )}

      {categories.isSuccess && (
        <ul className="mt-2 space-y-1">
          <li>
            <Link
              to={linkTo(undefined)}
              className={linkClass(filters.categoryId === undefined)}
              aria-current={filters.categoryId === undefined ? 'page' : undefined}
            >
              Tất cả sản phẩm
            </Link>
          </li>
          {categories.data.items.map((category) => (
            <li key={category.id}>
              <Link
                to={linkTo(category.id)}
                className={linkClass(filters.categoryId === category.id)}
                aria-current={filters.categoryId === category.id ? 'page' : undefined}
              >
                {category.name}
              </Link>
              {category.children.length > 0 && (
                <ul className="mt-1 space-y-1 pl-4">
                  {category.children.map((child) => (
                    <li key={child.id}>
                      <Link
                        to={linkTo(child.id)}
                        className={linkClass(filters.categoryId === child.id)}
                        aria-current={filters.categoryId === child.id ? 'page' : undefined}
                      >
                        {child.name}
                      </Link>
                    </li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ul>
      )}
    </nav>
  )
}
