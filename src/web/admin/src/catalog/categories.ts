import { useQuery } from '@tanstack/react-query'
import { apiFetch, type components } from '../api/client'

export type Category = components['schemas']['CategoryResponse']
type CategoryListResponse = components['schemas']['PagedResponseOfCategoryResponse']

export type CategoryNode = Category & { children: Category[] }

/** The API's largest page. Categories are created by hand and few, so one page holds them all. */
export const categoryPageSize = 100

export const adminCategoriesKey = ['admin', 'categories'] as const

/** Every category, in the API's order: sort order, then name. */
export function useAdminCategories() {
  return useQuery({
    queryKey: adminCategoriesKey,
    queryFn: ({ signal }) =>
      apiFetch<CategoryListResponse>(`/api/admin/categories?page=1&pageSize=${categoryPageSize}`, { signal }),
  })
}

/** Top-level categories with their sub-categories (at most two levels, Glossary: Category tree). */
export function buildCategoryTree(categories: Category[]): CategoryNode[] {
  return categories
    .filter((category) => category.parentId === null)
    .map((parent) => ({ ...parent, children: categories.filter((category) => category.parentId === parent.id) }))
}
