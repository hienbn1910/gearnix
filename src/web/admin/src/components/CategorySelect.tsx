import type { SelectHTMLAttributes } from 'react'
import { buildCategoryTree, type Category } from '../catalog/categories'

type Props = SelectHTMLAttributes<HTMLSelectElement> & {
  id: string
  label: string
  categories: Category[]
  /** The text of the empty choice, e.g. "Tất cả". */
  emptyLabel: string
  error?: string
}

/** A category drop-down that shows the tree: sub-categories are indented under their parent. */
export function CategorySelect({ id, label, categories, emptyLabel, error, className, ...select }: Props) {
  const errorId = `${id}-error`
  return (
    <div className={className}>
      <label htmlFor={id} className="block text-sm font-medium">
        {label}
      </label>
      <select
        id={id}
        name={id}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? errorId : undefined}
        className={`mt-1 w-full rounded-md border bg-white px-3 py-2 ${error ? 'border-danger' : 'border-border'}`}
        {...select}
      >
        <option value="">{emptyLabel}</option>
        {buildCategoryTree(categories).map((parent) => [
          <option key={parent.id} value={parent.id}>
            {parent.name}
          </option>,
          ...parent.children.map((child) => (
            <option key={child.id} value={child.id}>
              {'  — '}
              {child.name}
            </option>
          )),
        ])}
      </select>
      {error && (
        <p id={errorId} className="mt-1 text-sm text-danger">
          {error}
        </p>
      )}
    </div>
  )
}
