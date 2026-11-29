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

      {categories.isSuccess && categories.data.items.length === 0 && (
        <p className="mt-2 text-muted">Chưa có danh mục nào.</p>
      )}

      {categories.isSuccess && categories.data.items.length > 0 && (
        <ul className="mt-2 space-y-1">
          <li>
            <CategoryLink filters={filters} categoryId={undefined} name="Tất cả sản phẩm" />
          </li>
          {categories.data.items.map((category) => (
            <li key={category.id}>
              <CategoryLink filters={filters} categoryId={category.id} name={category.name} />
              {category.children.length > 0 && (
                <ul className="mt-1 space-y-1 pl-4">
                  {category.children.map((child) => (
                    <li key={child.id}>
                      <CategoryLink filters={filters} categoryId={child.id} name={child.name} />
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

type CategoryLinkProps = {
  filters: ProductFilters
  /** `undefined` is "all products". */
  categoryId: string | undefined
  name: string
}

function CategoryLink({ filters, categoryId, name }: CategoryLinkProps) {
  const selected = filters.categoryId === categoryId
  return (
    <Link
      to={{ search: writeFilters({ ...filters, categoryId, page: 1 }) }}
      aria-current={selected ? 'page' : undefined}
      className={selected ? 'font-semibold text-primary' : 'text-ink hover:text-primary-hover hover:underline'}
    >
      {name}
    </Link>
  )
}
