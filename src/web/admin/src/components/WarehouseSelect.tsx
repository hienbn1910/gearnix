import type { SelectHTMLAttributes } from 'react'
import type { Warehouse } from '../inventory/warehouses'

type Props = SelectHTMLAttributes<HTMLSelectElement> & {
  id: string
  label: string
  warehouses: Warehouse[]
  /** The text of the empty choice, e.g. "Tất cả kho"; omit to have no empty choice. */
  emptyLabel?: string
}

/** A labelled warehouse select. Inactive warehouses stay listed and are marked: they still hold stock. */
export function WarehouseSelect({ id, label, warehouses, emptyLabel, className, ...select }: Props) {
  return (
    <div className={className}>
      <label htmlFor={id} className="block text-sm font-medium">
        {label}
      </label>
      <select
        id={id}
        name={id}
        className="mt-1 w-full rounded-md border border-border bg-white px-3 py-2"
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
    </div>
  )
}
