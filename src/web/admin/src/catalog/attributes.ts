import { z } from 'zod'

// Attributes tell one SKU of a product from another (e.g. color: "Đen"); values are always text.

export type AttributeRow = {
  /** A local key for React; not saved. */
  rowId: number
  key: string
  value: string
}

// The same limits as the API's CatalogJsonRules.
export const maxAttributes = 10

let nextRowId = 0
export function newAttributeRow(key = '', value = ''): AttributeRow {
  nextRowId += 1
  return { rowId: nextRowId, key, value }
}

export function attributesToRows(attributes: Record<string, string>): AttributeRow[] {
  return Object.entries(attributes).map(([key, value]) => newAttributeRow(key, value))
}

/** Validates the rows and turns them into the JSON object the API expects. */
export const attributesSchema = z
  .array(
    z
      .object({
        key: z.string().trim().min(1, 'Nhập tên thuộc tính.').max(50, 'Tối đa 50 ký tự.'),
        value: z.string().trim().max(200, 'Tối đa 200 ký tự.'),
      })
      .transform((row): [string, string] => [row.key, row.value]),
  )
  .max(maxAttributes, `Tối đa ${maxAttributes} thuộc tính.`)
  .superRefine((entries, ctx) => {
    const seen = new Set<string>()
    entries.forEach(([key], index) => {
      if (seen.has(key)) ctx.addIssue({ code: 'custom', path: [index, 'key'], message: 'Tên thuộc tính bị trùng.' })
      seen.add(key)
    })
  })
  .transform((entries): Record<string, string> => Object.fromEntries(entries))
