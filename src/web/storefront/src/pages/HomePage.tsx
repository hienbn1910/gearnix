import { useQuery } from '@tanstack/react-query'
import { apiFetch, type components } from '../api/client'
import { ErrorMessage } from '../components/ErrorMessage'

type CategoryTree = components['schemas']['CategoryTree']

export function HomePage() {
  const categories = useQuery({
    queryKey: ['categories'],
    queryFn: ({ signal }) => apiFetch<CategoryTree>('/api/categories', { signal }),
  })

  return (
    <section aria-labelledby="categories-heading">
      <h1 id="categories-heading" className="text-2xl font-bold">
        Danh mục sản phẩm
      </h1>

      {categories.isPending && (
        <p role="status" className="mt-4 text-muted">
          Đang tải danh mục…
        </p>
      )}

      {categories.isError && (
        <div className="mt-4">
          <ErrorMessage error={categories.error} onRetry={() => void categories.refetch()} />
        </div>
      )}

      {categories.isSuccess && categories.data.items.length === 0 && (
        <p className="mt-4 text-muted">Chưa có danh mục nào.</p>
      )}

      {categories.isSuccess && categories.data.items.length > 0 && (
        <ul className="mt-4 grid gap-4 sm:grid-cols-2">
          {categories.data.items.map((category) => (
            <li key={category.id} className="rounded-md border border-border bg-white p-4">
              <h2 className="font-semibold">{category.name}</h2>
              {category.children.length > 0 && (
                <ul className="mt-2 space-y-1 text-muted">
                  {category.children.map((child) => (
                    <li key={child.id}>{child.name}</li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
