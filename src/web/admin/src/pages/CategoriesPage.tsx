import { useState } from 'react'
import { type Category, buildCategoryTree, categoryPageSize, useAdminCategories } from '../catalog/categories'
import { CategoryForm } from '../components/CategoryForm'
import { ErrorMessage } from '../components/ErrorMessage'

export function CategoriesPage() {
  const categories = useAdminCategories()
  const [editing, setEditing] = useState<Category>()
  const [notice, setNotice] = useState<string>()

  const items = categories.data?.items ?? []
  const tree = buildCategoryTree(items)
  const topLevel = items.filter((item) => item.parentId === null)

  const startEdit = (category: Category) => {
    setNotice(undefined)
    setEditing(category)
  }

  return (
    <div>
      <title>Gearnix Admin — Danh mục</title>
      <h1 className="text-2xl font-bold">Danh mục</h1>

      {notice && (
        <p role="status" className="mt-4 rounded-md border border-primary bg-white p-3 text-primary">
          {notice}
        </p>
      )}

      <div className="mt-4 grid gap-6 lg:grid-cols-[1fr_22rem]">
        <section aria-label="Cây danh mục" className="min-w-0">
          {categories.isPending && (
            <p role="status" className="text-muted">
              Đang tải danh mục…
            </p>
          )}
          {categories.isError && <ErrorMessage error={categories.error} onRetry={() => void categories.refetch()} />}
          {categories.isSuccess && items.length === 0 && <p className="text-muted">Chưa có danh mục nào.</p>}
          {categories.isSuccess && Number(categories.data.totalCount) > categoryPageSize && (
            <p role="alert" className="mb-3 text-danger">
              Chỉ hiển thị {categoryPageSize} trên {categories.data.totalCount} danh mục.
            </p>
          )}

          {tree.length > 0 && (
            <div className="overflow-x-auto">
              <table className="w-full border-collapse bg-white text-left">
                <thead>
                  <tr className="border-b border-border">
                    <th scope="col" className="p-2">Tên</th>
                    <th scope="col" className="p-2">Slug</th>
                    <th scope="col" className="p-2">Thứ tự</th>
                    <th scope="col" className="p-2"><span className="sr-only">Thao tác</span></th>
                  </tr>
                </thead>
                <tbody>
                  {tree.flatMap((parent) => [
                    <CategoryRow key={parent.id} category={parent} level={1} onEdit={startEdit} />,
                    ...parent.children.map((child) => (
                      <CategoryRow key={child.id} category={child} level={2} onEdit={startEdit} />
                    )),
                  ])}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <aside>
          {categories.isSuccess && (
            <CategoryForm
              key={editing?.id ?? 'new'}
              category={editing}
              topLevel={topLevel}
              hasChildren={editing !== undefined && items.some((item) => item.parentId === editing.id)}
              onDone={(message) => {
                setEditing(undefined)
                setNotice(message)
              }}
              onCancel={() => setEditing(undefined)}
            />
          )}
        </aside>
      </div>
    </div>
  )
}

type RowProps = {
  category: Category
  level: 1 | 2
  onEdit: (category: Category) => void
}

function CategoryRow({ category, level, onEdit }: RowProps) {
  return (
    <tr className="border-b border-border">
      <td className={`p-2 ${level === 1 ? 'font-semibold' : 'pl-8'}`}>{category.name}</td>
      <td className="p-2 text-sm break-all text-muted">{category.slug}</td>
      <td className="p-2">{category.sortOrder}</td>
      <td className="p-2 text-right">
        <button type="button" onClick={() => onEdit(category)} className="text-primary underline hover:text-primary-hover">
          Sửa<span className="sr-only"> {category.name}</span>
        </button>
      </td>
    </tr>
  )
}
