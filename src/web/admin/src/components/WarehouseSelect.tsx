import type { SelectHTMLAttributes } from 'react'
import type { Warehouse } from '../inventory/warehouses'

type Props = SelectHTMLAttributes<HTMLSelectElement> & {
  id: string
  label: string
  warehouses: Warehouse[]
  /** The text of the empty choice, e.g. "Tất cả kho"; omit to have no empty choice. */
  emptyLabel?: string
  error?: string
}

/** A labelled warehouse select. Inactive warehouses stay listed and are marked: they still hold stock. */
export function WarehouseSelect({ id, label, warehouses, emptyLabel, error, className, ...select }: Props) {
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
        {emptyLabel !== undefined && <option value="">{emptyLabel}</option>}
        {warehouses.map((warehouse) => (
          <option key={warehouse.id} value={warehouse.id}>
            {warehouse.code} — {warehouse.name}
            {warehouse.isActive ? '' : ' (ngừng hoạt động)'}
          </option>
        ))}
      </select>
      {error && (
        <p id={errorId} className="mt-1 text-sm text-danger">
          {error}
        </p>
      )}
    </div>
  )
}
