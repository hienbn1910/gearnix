const vnd = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND' })

/**
 * Formats an amount as Vietnamese đồng, e.g. "12.990.000 ₫".
 * The generated types allow a string because the API can also read numbers from strings; JSON sends numbers.
 */
export function formatVnd(amount: number | string): string {
  return vnd.format(Number(amount))
}
