import { useQuery } from '@tanstack/react-query'
import { type KeyboardEvent, useEffect, useId, useRef, useState } from 'react'
import { apiFetch, type components } from '../api/client'
import type { PickedSku, SkuLookupItem } from '../inventory/skus'
import { errorMessage } from '../lib/messages'

type SkuLookupResponse = components['schemas']['PagedResponseOfSkuLookupItem']

/** The API's lookup limits (SkuLookupQueryValidator). */
const minLength = 2
const maxLength = 100
const debounceMs = 300

type Props = {
  id: string
  label: string
  value: PickedSku | undefined
  onChange: (sku: SkuLookupItem | undefined) => void
  /** SKUs that may not be chosen here, e.g. those already on another goods receipt line. */
  excludedSkuIds?: readonly string[]
  error?: string
}

/**
 * Find a SKU by the start of its code or part of its product name (GET /api/admin/skus), then pick it.
 * A combobox: type, move with the arrow keys, choose with Enter or a click, close with Escape.
 */
export function SkuPicker({ id, label, value, onChange, excludedSkuIds = [], error }: Props) {
  const listId = useId()
  const inputRef = useRef<HTMLInputElement>(null)
  const changeRef = useRef<HTMLButtonElement>(null)
  // Where focus goes after a choice: the element the user was on disappears, so it must not fall to the page.
  const focusNext = useRef<'input' | 'change'>(undefined)
  const [text, setText] = useState('')
  const [search, setSearch] = useState('')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(0)

  // Wait until typing pauses, so each keystroke does not send a request.
  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(text.trim()), debounceMs)
    return () => window.clearTimeout(timer)
  }, [text])

  useEffect(() => {
    if (focusNext.current === 'change') changeRef.current?.focus()
    if (focusNext.current === 'input') inputRef.current?.focus()
    focusNext.current = undefined
  }, [value])

  const results = useQuery({
    queryKey: ['admin', 'skus', search],
    queryFn: ({ signal }) =>
      apiFetch<SkuLookupResponse>(`/api/admin/skus?${new URLSearchParams({ q: search }).toString()}`, { signal }),
    enabled: search.length >= minLength,
  })
  const found = results.data?.items ?? []
  const options = found.filter((sku) => !excludedSkuIds.includes(sku.skuId))
  const errorId = `${id}-error`
  const errorText = error && (
    <p id={errorId} className="mt-1 text-sm text-danger">
      {error}
    </p>
  )

  const choose = (sku: SkuLookupItem) => {
    focusNext.current = 'change'
    onChange(sku)
    setText('')
    setSearch('')
    setOpen(false)
  }

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      setOpen(true)
      setActive((index) => Math.max(0, Math.min(index + 1, options.length - 1)))
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      setActive((index) => Math.max(index - 1, 0))
    } else if (event.key === 'Enter' && open && options[active] !== undefined) {
      event.preventDefault()
      choose(options[active])
    } else if (event.key === 'Escape') {
      setOpen(false)
    }
  }

  const showList = open && search.length >= minLength

  if (value !== undefined) {
    return (
      <div>
        <span className="block text-sm font-medium">{label}</span>
        <div
          className={`mt-1 flex items-center gap-2 rounded-md border bg-white px-3 py-2 ${error ? 'border-danger' : 'border-border'}`}
        >
          <span className="flex-1">{value.label}</span>
          {/* The field's id and error sit on this button, so focusing an error on a chosen SKU lands here. */}
          <button
            ref={changeRef}
            id={id}
            type="button"
            aria-describedby={error ? errorId : undefined}
            onClick={() => {
              focusNext.current = 'input'
              onChange(undefined)
            }}
            className="text-sm text-primary underline hover:text-primary-hover"
            aria-label={`Bỏ chọn ${value.label}`}
          >
            Đổi
          </button>
        </div>
        {errorText}
      </div>
    )
  }

  return (
    <div className="relative">
      <label htmlFor={id} className="block text-sm font-medium">
        {label}
      </label>
      <input
        ref={inputRef}
        id={id}
        name={id}
        type="search"
        role="combobox"
        autoComplete="off"
        maxLength={maxLength}
        placeholder="Mã SKU hoặc tên sản phẩm (ít nhất 2 ký tự)"
        aria-expanded={showList}
        aria-controls={showList ? listId : undefined}
        aria-autocomplete="list"
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? errorId : undefined}
        aria-activedescendant={showList && options[active] ? `${listId}-${active}` : undefined}
        value={text}
        onChange={(event) => {
          setText(event.target.value)
          setOpen(true)
          setActive(0)
        }}
        onKeyDown={onKeyDown}
        onBlur={() => setOpen(false)}
        className={`mt-1 w-full rounded-md border bg-white px-3 py-2 ${error ? 'border-danger' : 'border-border'}`}
      />
      {showList && (
        <ul
          id={listId}
          role="listbox"
          aria-label="Kết quả tìm SKU"
          className="absolute z-10 mt-1 max-h-72 w-full overflow-y-auto rounded-md border border-border bg-white shadow"
        >
          {results.isPending && <li className="p-2 text-muted">Đang tìm…</li>}
          {results.isError && <li className="p-2 text-danger">{errorMessage(results.error)}</li>}
          {results.isSuccess && options.length === 0 && (
            <li className="p-2 text-muted">
              {found.length === 0 ? 'Không tìm thấy SKU phù hợp.' : 'Các SKU tìm thấy đều đã có ở dòng khác.'}
            </li>
          )}
          {options.map((sku, index) => (
            <li
              key={sku.skuId}
              id={`${listId}-${index}`}
              role="option"
              aria-selected={index === active}
              // mousedown, not click: it runs before the input's blur closes the list.
              onMouseDown={(event) => {
                event.preventDefault()
                choose(sku)
              }}
              className={`cursor-pointer p-2 ${index === active ? 'bg-surface' : ''}`}
            >
              <span className="font-medium">{sku.skuCode}</span> — {sku.productName}
              <span className="text-sm text-muted">
                {' '}
                ({sku.variantName}){!sku.skuIsActive || !sku.productIsActive ? ' (ngừng bán)' : ''}
              </span>
            </li>
          ))}
        </ul>
      )}
      {errorText}
    </div>
  )
}
