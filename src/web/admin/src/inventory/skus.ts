import type { components } from '../api/client'

export type SkuLookupItem = components['schemas']['SkuLookupItem']

/** What a SKU picker shows for a chosen SKU. */
export type PickedSku = { skuId: string; label: string }

/** e.g. "NOVAX-128-BLK — Điện thoại Nova X". */
export function skuLabel(sku: Pick<SkuLookupItem, 'skuCode' | 'productName'>): string {
  return `${sku.skuCode} — ${sku.productName}`
}
