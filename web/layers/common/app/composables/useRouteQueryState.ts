import { isChampionPosition, type ChampionPosition } from '#shared/utils/positions'
import { firstParamValue } from '#common/utils/route-params'

/**
 * 1-indexed current page sourced from `?page=` — so back/forward + direct
 * links stay in sync with the list state — plus its setter. Non-numeric or
 * <1 values coerce to 1 (the same clamping the backend does for safety, but
 * doing it here keeps the URL stable while the page mounts). `setPage`
 * strips `?page=` when landing back on page 1, keeping the URL identical to
 * the natural landing state instead of carrying a redundant `?page=1`.
 */
export function useRoutePage() {
  const route = useRoute()
  const router = useRouter()

  const currentPage = computed<number>(() => {
    const raw = firstParamValue(route.query.page)
    const parsed = Number.parseInt(raw ?? '', 10)
    return Number.isFinite(parsed) && parsed >= 1 ? parsed : 1
  })

  async function setPage(next: number) {
    const clamped = Math.max(1, Math.floor(next))
    if (clamped === currentPage.value) return
    const nextQuery = { ...route.query }
    if (clamped === 1) delete nextQuery.page
    else nextQuery.page = String(clamped)
    await router.replace({ query: nextQuery })
  }

  return { currentPage, setPage }
}

/**
 * Champion filter sourced from `?championId=` so deep links and back/forward
 * keep the selection. Invalid or non-positive values fall back to "no
 * filter" instead of reflecting attacker-controlled query params back
 * through the API.
 */
export function useRouteQueryChampionId() {
  const route = useRoute()
  return computed<number | null>(() => {
    const raw = firstParamValue(route.query.championId)
    const parsed = Number.parseInt(raw ?? '', 10)
    return Number.isFinite(parsed) && parsed > 0 ? parsed : null
  })
}

/**
 * Position filter sourced from `?position=` (Riot uppercase enum —
 * TOP/JUNGLE/...). The guard rejects garbage values so an
 * attacker-controlled query never reaches the API.
 */
export function useRouteQueryPosition() {
  const route = useRoute()
  return computed<ChampionPosition | null>(() => {
    const raw = firstParamValue(route.query.position)
    return isChampionPosition(raw) ? raw : null
  })
}

/** A query-string patch: a value sets its param, `null` or `''` clears it, `undefined` leaves it alone. */
export type RouteQueryPatch = Record<string, string | null | undefined>

/**
 * Patches the current URL's query in one `router.replace`: built from the query
 * as it stands, so whatever else the URL carries (`utm_source`, another filter)
 * survives, and several params change together — a table's sort is a column
 * *and* a direction, and setting them one at a time would push two history
 * states and fire two requests.
 *
 * `resetPage` drops `?page=`, as every filter of a paginated list must: staying
 * on, say, page 5 after narrowing the filter risks landing past the new total.
 */
export function usePatchRouteQuery() {
  const route = useRoute()
  const router = useRouter()

  return async function patchRouteQuery(updates: RouteQueryPatch, options: { resetPage?: boolean } = {}) {
    const patched = Object.entries(updates).filter(([, value]) => value !== undefined)
    const cleared = new Set(patched.filter(([, value]) => !value).map(([name]) => name))
    if (options.resetPage) cleared.add('page')
    const kept = Object.entries(route.query).filter(([name]) => !cleared.has(name))
    await router.replace({ query: Object.fromEntries([...kept, ...patched.filter(([, value]) => value)]) })
  }
}
