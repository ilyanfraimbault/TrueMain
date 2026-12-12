import type { PositionFilter } from '#shared/utils/positions'
import { resolveEloBracket } from '#shared/utils/elo-brackets'
import { defaultEloBracketFor, type ChampionScope } from '#common/utils/champion-scope'
import {
  EVERYONE_QUERY_PARAM,
  EVERYONE_QUERY_VALUE,
  resolveTruemainsOnly,
} from '#common/utils/champion-population'
import { firstParamValue } from '#common/utils/route-params'

/** The champion slice in the URL; `scope` decides the rank it opens on (`defaultEloBracketFor`). */
export function useChampionFilters(scope: ChampionScope['kind'] = 'global') {
  const route = useRoute()
  const defaultEloBracket = defaultEloBracketFor(scope)

  const filters = computed(() => {
    // Always resolves to a concrete bracket — never `undefined`. The page
    // default is no longer the server's (`ALL`), so "no param" can't mean "send
    // no param": every consumer forwards this value explicitly, otherwise the
    // page would render Master+ in its header while fetching every tier. A
    // hand-typed / shared `?elo=gold` is upper-cased and honoured like the
    // backend does; junk falls back to the page default rather than widening to
    // every tier under a header that says Master+.
    const eloBracket = resolveEloBracket(firstParamValue(route.query.elo), defaultEloBracket)

    // `vs` holds the lane opponent (#923). Parsed to a positive int so a junk
    // value is dropped rather than forwarded to the API as garbage.
    const rawOpponent = Number.parseInt(firstParamValue(route.query.vs) ?? '', 10)
    const opponentChampionId = Number.isFinite(rawOpponent) && rawOpponent > 0 ? rawOpponent : undefined

    // Population filter (#1346). Only the opt-out is ever in the URL
    // (`?everyone=1`), so the resting URL stays clean like the bracket's. The
    // rule itself — on by default, and forced on by a pinned matchup — lives in
    // `resolveTruemainsOnly` so it can be tested without a Nuxt context.
    const truemainsOnly = resolveTruemainsOnly(
      firstParamValue(route.query[EVERYONE_QUERY_PARAM]),
      opponentChampionId,
    )

    return {
      patch: firstParamValue(route.query.patch) || undefined,
      position: firstParamValue(route.query.position) || undefined,
      eloBracket,
      truemainsOnly,
      opponentChampionId,
    }
  })

  // The default bracket is not a filter — it is the page's resting state, so
  // it must not light up the "filters active" affordances on an untouched page.
  const hasFilters = computed(() =>
    Boolean(filters.value.patch || filters.value.position
      || filters.value.eloBracket !== defaultEloBracket
      || !filters.value.truemainsOnly
      || filters.value.opponentChampionId),
  )

  const patchRouteQuery = usePatchRouteQuery()
  /** A number param: `undefined` leaves it, a falsy one clears it. */
  const idParam = (value: number | null | undefined) => (value === undefined ? undefined : value ? String(value) : null)

  // `undefined` = leave the field alone, `null` = clear it, string/number =
  // set it. Pass `resetPage: true` on paginated pages so a filter change
  // drops `?page=` and anchors back on page 1 — otherwise switching from a
  // 5-page result to a single-page one leaves `?page=4` in the URL and the
  // list silently renders empty. All params transition in a single
  // router.replace so the URL updates atomically.
  function setFilter(updates: {
    patch?: string | null
    position?: PositionFilter | null
    championId?: number | null
    eloBracket?: string | null
    truemainsOnly?: boolean
    opponentChampionId?: number | null
  }, options: { resetPage?: boolean } = {}) {
    const { eloBracket, truemainsOnly } = updates
    return patchRouteQuery({
      patch: updates.patch,
      position: updates.position,
      championId: idParam(updates.championId),
      // Dropped at the page default so the resting URL stays clean; every other
      // bracket is pinned — `ALL` included, a deliberate choice rather than the
      // absence of one.
      elo: eloBracket === undefined ? undefined : eloBracket !== defaultEloBracket ? eloBracket : null,
      // Only the opt-out is written: `truemainsOnly` is the resting state.
      [EVERYONE_QUERY_PARAM]: truemainsOnly === undefined ? undefined : truemainsOnly ? null : EVERYONE_QUERY_VALUE,
      vs: idParam(updates.opponentChampionId),
    }, options)
  }

  return { filters, hasFilters, setFilter }
}
