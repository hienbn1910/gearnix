import { z } from 'zod'

// Specs are a flat JSON object whose values keep their type: text, number or yes/no (Workflow.md §6.1).
// The form edits them as rows, so a number stays a number and yes/no stays a boolean when saved again.

export type SpecType = 'text' | 'number' | 'boolean'

export type SpecRow = {
  /** A local key for React; not saved. */
  rowId: number
  key: string
  type: SpecType
  value: string
}

export type SpecValue = string | number | boolean

// The same limits as the API's CatalogJsonRules.
export const maxSpecs = 30
const keyMaxLength = 50
const textMaxLength = 200

let nextRowId = 0
export function newSpecRow(key = '', type: SpecType = 'text', value = ''): SpecRow {
  nextRowId += 1
  return { rowId: nextRowId, key, type, value }
}

/** Rows for the editor, each typed by its JSON value. */
export function specsToRows(specs: Record<string, unknown>): SpecRow[] {
  return Object.entries(specs).map(([key, value]) => {
    if (typeof value === 'boolean') return newSpecRow(key, 'boolean', String(value))
    if (typeof value === 'number') return newSpecRow(key, 'number', String(value))
    return newSpecRow(key, 'text', String(value))
  })
}

const specRowSchema = z
  .object({
    key: z.string().trim().min(1, 'Nhập tên thông số.').max(keyMaxLength, `Tối đa ${keyMaxLength} ký tự.`),
    type: z.enum(['text', 'number', 'boolean']),
    value: z.string(),
  })
  .transform((row, ctx): [string, SpecValue] => {
    if (row.type === 'number') {
      // Plain decimal numbers only (not "1e5" or "0x10"); Vietnamese uses a decimal comma: "13,3" is 13.3.
      const text = row.value.trim()
      const number = Number(text.replace(',', '.'))
      if (!/^-?\d+([.,]\d+)?$/.test(text) || !Number.isFinite(number)) {
        ctx.addIssue({ code: 'custom', path: ['value'], message: 'Nhập một số, ví dụ 16 hoặc 13,3.' })
        return z.NEVER
      }
      return [row.key, number]
    }
    if (row.type === 'boolean') return [row.key, row.value === 'true']
    const text = row.value.trim()
    if (text.length > textMaxLength) {
      ctx.addIssue({ code: 'custom', path: ['value'], message: `Tối đa ${textMaxLength} ký tự.` })
      return z.NEVER
    }
    return [row.key, text]
  })

/** Validates the rows and turns them into the JSON object the API expects. */
export const specsSchema = z
  .array(specRowSchema)
  .max(maxSpecs, `Tối đa ${maxSpecs} thông số.`)
  .superRefine((entries, ctx) => {
    const seen = new Set<string>()
    entries.forEach(([key], index) => {
      if (seen.has(key)) ctx.addIssue({ code: 'custom', path: [index, 'key'], message: 'Tên thông số bị trùng.' })
      seen.add(key)
    })
  })
  .transform((entries): Record<string, SpecValue> => Object.fromEntries(entries))
