import { type AttributeRow, maxAttributes, newAttributeRow } from '../catalog/attributes'
import type { FieldErrors } from '../lib/forms'

type Props = {
  rows: AttributeRow[]
  onChange: (rows: AttributeRow[]) => void
  errors: FieldErrors
}

/** Attributes as rows of name and value. Input ids match the form's error keys ("attributes.0.key"). */
export function AttributesEditor({ rows, onChange, errors }: Props) {
  const update = (rowId: number, changes: Partial<AttributeRow>) =>
    onChange(rows.map((row) => (row.rowId === rowId ? { ...row, ...changes } : row)))

  return (
    <fieldset>
      <legend className="text-sm font-medium">Thuộc tính (ví dụ color: Đen)</legend>
      {/* id and tabIndex let focusFirstError move focus to a message about the whole list. */}
      {errors.attributes && (
        <p id="attributes" tabIndex={-1} className="mt-1 text-sm text-danger">
          {errors.attributes}
        </p>
      )}
      <div className="mt-2 space-y-3">
        {rows.map((row, index) => {
          const keyId = `attributes.${index}.key`
          const valueId = `attributes.${index}.value`
          return (
            <div key={row.rowId} className="grid gap-2 sm:grid-cols-[1fr_1fr_auto] sm:items-start">
              {[
                { id: keyId, label: `Tên thuộc tính ${index + 1}`, placeholder: 'Tên', field: 'key' as const },
                { id: valueId, label: `Giá trị của thuộc tính ${index + 1}`, placeholder: 'Giá trị', field: 'value' as const },
              ].map((input) => (
                <div key={input.id}>
                  <label htmlFor={input.id} className="sr-only">
                    {input.label}
                  </label>
                  <input
                    id={input.id}
                    placeholder={input.placeholder}
                    value={row[input.field]}
                    onChange={(e) => update(row.rowId, { [input.field]: e.target.value })}
                    aria-invalid={errors[input.id] ? true : undefined}
                    aria-describedby={errors[input.id] ? `${input.id}-error` : undefined}
                    className={`w-full rounded-md border bg-white px-3 py-2 ${errors[input.id] ? 'border-danger' : 'border-border'}`}
                  />
                  {errors[input.id] && (
                    <p id={`${input.id}-error`} className="mt-1 text-sm text-danger">
                      {errors[input.id]}
                    </p>
                  )}
                </div>
              ))}
              <button
                type="button"
                onClick={() => onChange(rows.filter((other) => other.rowId !== row.rowId))}
                className="rounded-md border border-border bg-white px-3 py-2 hover:border-danger hover:text-danger"
              >
                Xóa<span className="sr-only"> thuộc tính {index + 1}</span>
              </button>
            </div>
          )
        })}
      </div>
      <button
        type="button"
        onClick={() => onChange([...rows, newAttributeRow()])}
        disabled={rows.length >= maxAttributes}
        className="mt-3 rounded-md border border-border bg-white px-3 py-2 hover:border-primary hover:text-primary-hover disabled:text-muted"
      >
        Thêm thuộc tính
      </button>
    </fieldset>
  )
}
