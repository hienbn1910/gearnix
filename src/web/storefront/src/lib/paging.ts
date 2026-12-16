/** Items per page on every list. */
export const pageSize = 20

const maxPage = 10_000 // the API's limit (Workflow.md §9)
const wholeNumberPattern = /^\d{1,10}$/

/** A whole number from the address bar; `undefined` when it is missing, not a number or above `max`. */
export function readWholeNumber(value: string | null, max: number): number | undefined {
  if (value === null || !wholeNumberPattern.test(value)) return undefined
  const number = Number(value)
  return number <= max ? number : undefined
}

/** The page in the address bar; anything invalid means page 1. */
export function readPage(params: URLSearchParams): number {
  const page = readWholeNumber(params.get('page'), maxPage)
  return page !== undefined && page >= 1 ? page : 1
}
