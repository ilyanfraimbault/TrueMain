import type { LocationQuery, LocationQueryRaw } from 'vue-router'

/**
 * The open tab of a page, read from and written to `?<key>=`. The fallback tab stays
 * out of the URL, and anything outside `values` reads as the fallback.
 *
 * A writable computed over the route rather than a ref mirrored both ways: the ⌘K
 * palette (#1415) links into a tab while the page may already be open — the
 * component is reused, setup does not re-run, only the query moves — and the route
 * is then the one source of truth. `otherQuery` lets a tab drop or keep the query
 * keys that belong to another one.
 */
export function useQueryTab<T extends string>(
  key: string,
  values: readonly T[],
  fallback: T,
  options: { otherQuery?: (value: T, query: LocationQuery) => LocationQueryRaw } = {},
) {
  const route = useRoute()
  const router = useRouter()
  return computed<T>({
    get: () => {
      const raw = queryString(route.query[key])
      return raw !== null && (values as readonly string[]).includes(raw) ? raw as T : fallback
    },
    set: (value) => {
      const rest = options.otherQuery?.(value, route.query) ?? route.query
      router.replace({ query: { ...rest, [key]: value === fallback ? undefined : value } })
    },
  })
}
