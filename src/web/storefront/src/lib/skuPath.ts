/** The product page with this SKU selected. */
export function skuPath(productSlug: string, skuId: string): string {
  return `/products/${encodeURIComponent(productSlug)}?sku=${encodeURIComponent(skuId)}`
}
