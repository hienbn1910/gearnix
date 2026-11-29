import { maxSpecs, newSpecRow, type SpecRow, type SpecType } from '../catalog/specs'
import type { FieldErrors } from '../lib/forms'

type Props = {
  rows: SpecRow[]
  onChange: (rows: SpecRow[]) => void
  errors: FieldErrors
}

const typeLabels: Record<SpecType, string> = { text: 'Chữ', number: 'Số', boolean: 'Có/Không' }

/** Specs as rows of name, type and value. Input ids match the form's error keys ("specs.0.key"). */
export function SpecsEditor({ rows, onChange, errors }: Props) {
  const update = (rowId: number, changes: Partial<SpecRow>) =>
    onChange(rows.map((row) => (row.rowId === rowId ? { ...row, ...changes } : row)))

  return (
    <fieldset>
      <legend className="text-sm font-medium">Thông số kỹ thuật</legend>
      {/* id and tabIndex let focusFirstError move focus to a message about the whole list. */}
      {errors.specs && (
        <p id="specs" tabIndex={-1} className="mt-1 text-sm text-danger">
          {errors.specs}
        </p>
      )}
      {rows.length === 0 && <p className="mt-1 text-sm text-muted">Chưa có thông số nào.</p>}

      <div className="mt-2 space-y-3">
        {rows.map((row, index) => {
          const keyId = `specs.${index}.key`
          const valueId = `specs.${index}.value`
          const typeId = `specs.${index}.type`
          return (
            <div key={row.rowId} className="grid gap-2 sm:grid-cols-[1fr_8rem_1fr_auto] sm:items-start">
              <div>
                <label htmlFor={keyId} className="sr-only">
                  Tên thông số {index + 1}
                </label>
                <input
                  id={keyId}
                  placeholder="Tên, ví dụ ram"
                  value={row.key}
                  onChange={(e) => update(row.rowId, { key: e.target.value })}
                  aria-invalid={errors[keyId] ? true : undefined}
                  aria-describedby={errors[keyId] ? `${keyId}-error` : undefined}
                  className={`w-full rounded-md border bg-white px-3 py-2 ${errors[keyId] ? 'border-danger' : 'border-border'}`}
                />
                {errors[keyId] && (
                  <p id={`${keyId}-error`} className="mt-1 text-sm text-danger">
                    {errors[keyId]}
                  </p>
                )}
              </div>

              <div>
                <label htmlFor={typeId} className="sr-only">
                  Loại của thông số {index + 1}
                </label>
                <select
                  id={typeId}
                  value={row.type}
                  // A new type starts from an empty value, except yes/no, which starts at "Có".
                  onChange={(e) => {
                    const type = e.target.value as SpecType
                    update(row.rowId, { type, value: type === 'boolean' ? 'true' : '' })
                  }}
                  className="w-full rounded-md border border-border bg-white px-3 py-2"
                >
                  {(Object.keys(typeLabels) as SpecType[]).map((type) => (
                    <option key={type} value={type}>
                      {typeLabels[type]}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor={valueId} className="sr-only">
                  Giá trị của thông số {index + 1}
                </label>
                {row.type === 'boolean' ? (
                  <select
                    id={valueId}
                    value={row.value}
                    onChange={(e) => update(row.rowId, { value: e.target.value })}
                    className="w-full rounded-md border border-border bg-white px-3 py-2"
                  >
                    <option value="true">Có</option>
                    <option value="false">Không</option>
                  </select>
                ) : (
                  <input
                    id={valueId}
                    inputMode={row.type === 'number' ? 'decimal' : undefined}
                    placeholder={row.type === 'number' ? 'Ví dụ 16' : 'Giá trị'}
                    value={row.value}
                    onChange={(e) => update(row.rowId, { value: e.target.value })}
                    aria-invalid={errors[valueId] ? true : undefined}
                    aria-describedby={errors[valueId] ? `${valueId}-error` : undefined}
                    className={`w-full rounded-md border bg-white px-3 py-2 ${errors[valueId] ? 'border-danger' : 'border-border'}`}
                  />
                )}
                {errors[valueId] && (
                  <p id={`${valueId}-error`} className="mt-1 text-sm text-danger">
                    {errors[valueId]}
                  </p>
                )}
              </div>

              <button
                type="button"
                onClick={() => onChange(rows.filter((other) => other.rowId !== row.rowId))}
                className="rounded-md border border-border bg-white px-3 py-2 hover:border-danger hover:text-danger"
              >
                Xóa<span className="sr-only"> thông số {index + 1}</span>
              </button>
            </div>
          )
        })}
      </div>

      <button
        type="button"
        onClick={() => onChange([...rows, newSpecRow()])}
        disabled={rows.length >= maxSpecs}
        className="mt-3 rounded-md border border-border bg-white px-3 py-2 hover:border-primary hover:text-primary-hover disabled:text-muted"
      >
        Thêm thông số
      </button>
    </fieldset>
  )
}
