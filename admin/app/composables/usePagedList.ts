import type { ComputedRef, Ref, UnwrapRef } from 'vue'

type FilterValue = string | number | boolean | undefined
type LooseQuery = Record<string, FilterValue | null>

/**
 * The query a paged list hands its read. Typed loosely on purpose: the filters' shape is
 * checked by `defaults`, and `useOps` checks the route; `Record<string, never>` lets it
 * flow into any route's query type without a cast at every call site.
 */
export type PagedQuery = ComputedRef<Record<string, never>>

export interface PagedListOptions<F extends Record<string, FilterValue>, R> {
  /** The resting filters: "Clear" assigns them, and a field that differs from them is active. */
  defaults: F
  /** Where the list opens when it is not at rest: a deep link's filters. */
  initial?: Partial<F>
  pageSize: number
  /** The read, handed the query: the filters, cleaned, plus `page` and `pageSize`. */
  fetch: (query: PagedQuery) => R
  /** Query parameters owned by the host (a prop, a parent's tab); a change also returns to page 1. */
  external?: () => LooseQuery
  /** Rewrites the filters before they are cleaned, for a field the endpoint names otherwise. */
  toQuery?: (filters: F) => LooseQuery
}

/** Typed-in fields reach the query this long after the last keystroke. */
const DEBOUNCE_MS = 300

/**
 * A field as the endpoint reads it: the `ALL` sentinel, an empty or blank string and an
 * unticked box are "no filter" and leave the parameter out; a string is trimmed.
 */
function cleanFilter(value: FilterValue | null): FilterValue {
  if (value === ALL || value === false || value === null) {
    return undefined
  }
  if (typeof value === 'string') {
    return value.trim() || undefined
  }
  return value
}

/**
 * One server-paginated, filtered list of the portal: one reactive filter object driving
 * one paged read.
 *
 * - **Reset** assigns `defaults`; **active** means a field differs from them (a blank
 *   search counts as empty).
 * - `search` is debounced, so typing does not fire a request per keystroke.
 * - `since` holds a "Since" window and is sent as the ISO bound sampled when the window
 *   changed (`frozenSince`): paging never slides it.
 * - Any change to the query except the page returns to page 1, so a narrower filter
 *   never strands the list on a page it no longer has.
 */
export function usePagedList<F extends Record<string, FilterValue>, R extends { data: Ref<unknown> }>(
  options: PagedListOptions<F, R>,
) {
  const { defaults, pageSize } = options
  const filters = reactive({ ...defaults, ...options.initial }) as UnwrapRef<F>

  const search = 'search' in defaults
    ? refDebounced(toRef(() => String((filters as F).search ?? '')), DEBOUNCE_MS)
    : null
  const since = 'since' in defaults
    ? frozenSince(toRef(() => (filters as F).since as SinceWindow))
    : null

  // Keeps its previous object while the cleaned filters read the same: the read deep-watches
  // its query, so a new but equal object (a keystroke the debounce holds back, a blank that
  // cleans to nothing) would send the page on screen again.
  const filterQuery = computed<Record<string, FilterValue>>((previous) => {
    const current: F = { ...(filters as F) }
    if (search) {
      Object.assign(current, { search: search.value })
    }
    if (since) {
      Object.assign(current, { since: since.value })
    }
    const mapped = options.toQuery ? options.toQuery(current) : current
    const out: Record<string, FilterValue> = {}
    for (const [key, value] of Object.entries({ ...mapped, ...options.external?.() })) {
      out[key] = cleanFilter(value)
    }
    return previous && JSON.stringify(previous) === JSON.stringify(out) ? previous : out
  })
  // The page is held with the filters it was chosen under and reads 1 under any other,
  // so a filter change and its return to page 1 reach `query` in one step: a watcher
  // resetting it afterwards would first let the read fire for the new filters' old page.
  const filterKey = computed(() => JSON.stringify(filterQuery.value))
  const chosen = shallowRef({ key: filterKey.value, page: 1 })
  const page = computed({
    get: () => (chosen.value.key === filterKey.value ? chosen.value.page : 1),
    set: (value: number) => {
      chosen.value = { key: filterKey.value, page: value }
    },
  })
  // Forgets the page once the filters move on, so coming back to them starts on page 1 too.
  watch(filterKey, (key) => {
    chosen.value = { key, page: 1 }
  })

  const query = computed(() => ({ ...filterQuery.value, page: page.value, pageSize })) as unknown as PagedQuery
  const fetched = options.fetch(query)

  const hasActiveFilters = computed(() => Object.keys(defaults).some(key =>
    cleanFilter((filters as F)[key]) !== cleanFilter(defaults[key])))

  function resetFilters() {
    Object.assign(filters, defaults)
  }

  /** The rows the filters match, `null` until a page under them has arrived: never a stand-in 0. */
  const total = computed(() => (fetched.data.value as { total?: number } | null | undefined)?.total ?? null)

  return { ...fetched, filters, filterQuery, page, pageSize, query, hasActiveFilters, resetFilters, total }
}
