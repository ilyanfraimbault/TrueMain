// Dev-only mock of the backend read API, opted into with `NUXT_DEV_MOCK_API=1`
// and mounted by `server/dev/api-mock-handler.ts`, which only `nuxt dev`
// registers. Deterministic, typed against the shared read models, and realistic
// enough to eyeball every page — champion list + detail (builds, runes, matchups,
// charts), truemains leaderboard, player profiles and match history — without a
// live backend. Its values are fixtures, not the backend's formulas: nothing
// here has to change when a backend rule does.
// All ids (champions, items, runes, summoner spells) are real Riot ids so the
// DDragon/CDragon-backed `/api/static/*` endpoints resolve genuine icons.
// This file is the router; the fixtures live per area in `api-mock/` (seeds,
// champions, matchups, players, matches, mains-comparison, composition-build,
// item-context).

import { mockChampionDetail, mockChampionDirectory, mockChampionOverview, mockChampionSummaries, mockChampionTierList, mockScaling, mockTrend } from './api-mock/champions'
import { mockCompositionBuild, mockCompositionBuildGames } from './api-mock/composition-build'
import { mockItemContext } from './api-mock/item-context'
import { mockMainsComparison } from './api-mock/mains-comparison'
import { mockMatchDetail, mockMatches } from './api-mock/matches'
import { mockMatchups, mockPlayerPerformance, mockSynergies, mockTrioSynergies } from './api-mock/matchups'
import { MOCK_PERSONAS, findPlayer, mockActivity, mockApexCutoffs, mockLeaderboard, mockPersona, mockProfile, mockRankHistory, mockSearch } from './api-mock/players'

// ─── Router ──────────────────────────────────────────────────────────────────

/**
 * Truthy iff the dev mock is enabled for this process. Matches an explicit
 * allowlist rather than `Boolean(...)` so falsy-looking opt-outs like
 * `NUXT_DEV_MOCK_API=0` or `=false` disable it (a bare `Boolean('0')` is
 * `true`), keeping the documented `=1` opt-in symmetric with env-managed
 * setups that toggle the flag by value.
 */
export function devApiMockEnabled(): boolean {
  const flag = process.env.NUXT_DEV_MOCK_API?.toLowerCase()
  return flag === '1' || flag === 'true'
}

/**
 * The failure knob (#1668): with `NUXT_DEV_MOCK_FAIL` set to a regular
 * expression, every mocked request whose `path?query` (plus the JSON body of a
 * POST) matches it answers a 500 instead of its fixture. Lets a page's failure
 * states be eyeballed without a backend — e.g. `NUXT_DEV_MOCK_FAIL='page=2'`
 * loads the first page of a listing and fails the pager click to the second.
 */
export function devApiMockForcedFailure(
  pathname: string,
  query: Record<string, unknown>,
  body: unknown,
): boolean {
  const pattern = process.env.NUXT_DEV_MOCK_FAIL
  if (!pattern) return false
  const search = new URLSearchParams(Object.entries(query).map(([key, value]) => [key, String(value)]))
  const subject = `${pathname}?${search}${body === undefined ? '' : JSON.stringify(body)}`
  return new RegExp(pattern).test(subject)
}

/**
 * `decodeURIComponent` that returns `undefined` on a malformed `%` sequence
 * (e.g. `foo%2`) instead of throwing a `URIError` — the caller treats that as
 * an unknown segment (clean 404) rather than letting it bubble up as a generic
 * Nitro 500.
 */
function safeDecodeURIComponent(value: string): string | undefined {
  try {
    return decodeURIComponent(value)
  }
  catch {
    return undefined
  }
}

/**
 * Resolve a mock payload for a backend API request, or `undefined` when the
 * path isn't one the mock serves (the caller then proxies as usual).
 *
 * @param path - Backend-relative path, no `/api` prefix or query string
 *   (e.g. `/champions/64/matchups`).
 * @param query - Parsed query params.
 */
export async function resolveDevApiMock(
  path: string,
  query: Record<string, unknown>,
  body?: unknown,
): Promise<unknown | undefined> {
  if (path === '/champions') return mockChampionSummaries()
  if (path === '/champions/directory') return mockChampionDirectory(query)
  if (path === '/champions/tierlist') return mockChampionTierList(query)
  if (path === '/champions/overview') return mockChampionOverview(query)

  const compositionGamesMatch = path.match(/^\/champions\/(\d+)\/composition-build\/games$/)
  if (compositionGamesMatch) return mockCompositionBuildGames(Number(compositionGamesMatch[1]), body, query)

  const compositionMatch = path.match(/^\/champions\/(\d+)\/composition-build$/)
  if (compositionMatch) return mockCompositionBuild(Number(compositionMatch[1]), body)

  // Two segments deep, so it has to be matched before the single-segment
  // champion route below (whose regex would otherwise not match at all).
  const trioMatch = path.match(/^\/champions\/(\d+)\/synergies\/trios$/)
  if (trioMatch) {
    return mockTrioSynergies(
      Number(trioMatch[1]),
      Number(query.partner) || 0,
      typeof query.partnerPosition === 'string' ? query.partnerPosition : '',
    )
  }

  const championMatch = path.match(/^\/champions\/(\d+)(?:\/([a-z-]+))?$/)
  if (championMatch) {
    const id = Number(championMatch[1])
    const sub = championMatch[2]
    const position = typeof query.position === 'string' && query.position ? query.position : undefined
    const eloBracket = typeof query.eloBracket === 'string' && query.eloBracket ? query.eloBracket : undefined
    const truemainsOnly = query.truemainsOnly !== 'false'
    const payload = await (
      sub === undefined ? mockChampionDetail(id, position, eloBracket, truemainsOnly)
      : sub === 'trend' ? mockTrend(id)
      : sub === 'scaling' ? mockScaling(id)
      : sub === 'item-context' ? mockItemContext(id, position)
      : sub === 'matchups' ? mockMatchups(id)
      : sub === 'synergies' ? mockSynergies(
          id,
          typeof query.partnerPosition === 'string' && query.partnerPosition ? query.partnerPosition : undefined,
        )
      : sub === 'mains-comparison' ? mockMainsComparison(
          id,
          typeof query.account === 'string' ? query.account : undefined,
          typeof query.main === 'string' ? query.main : undefined,
          position,
          typeof query.patch === 'string' && query.patch ? query.patch : undefined,
        )
      : Promise.resolve(undefined))
    if (payload === undefined) return undefined
    if (payload === null) {
      throw createError({ statusCode: 404, statusMessage: 'No data for this champion (dev mock)' })
    }
    return payload
  }

  if (path === '/truemains') return mockLeaderboard(query)

  if (path === '/players') {
    return { players: Object.values(MOCK_PERSONAS).map(persona => ({ slug: persona.slug, updatedAtUtc: '2026-10-13T00:00:00Z' })) }
  }

  const personaMatch = path.match(/^\/players\/([^/]+)$/)
  if (personaMatch) {
    const persona = mockPersona(safeDecodeURIComponent(personaMatch[1]!) ?? '')
    if (!persona) throw createError({ statusCode: 404, statusMessage: 'Unknown player (dev mock)' })
    return persona
  }
  if (/^\/ladder\/[^/]+\/apex-cutoffs$/.test(path)) return mockApexCutoffs(query)
  if (path === '/truemains/search') return mockSearch(typeof query.q === 'string' ? query.q : '')

  // Two segments deep, so it has to come before the single-segment player
  // routes below.
  const matchDetailMatch = path.match(/^\/truemains\/([^/]+)\/matches\/([A-Za-z0-9_]+)$/)
  if (matchDetailMatch) {
    const name = safeDecodeURIComponent(matchDetailMatch[1]!)
    const player = name === undefined ? undefined : findPlayer(name)
    if (!player) throw createError({ statusCode: 404, statusMessage: 'Unknown truemain (dev mock)' })
    const detail = await mockMatchDetail(player, matchDetailMatch[2]!)
    if (!detail) throw createError({ statusCode: 404, statusMessage: 'Unknown match (dev mock)' })
    return detail
  }

  const playerMatch = path.match(/^\/truemains\/([^/]+)\/(profile|rank-history|activity|matches)$/)
  if (playerMatch) {
    const name = safeDecodeURIComponent(playerMatch[1]!)
    const player = name === undefined ? undefined : findPlayer(name)
    if (!player) throw createError({ statusCode: 404, statusMessage: 'Unknown truemain (dev mock)' })
    if (playerMatch[2] === 'profile') return mockProfile(player)
    if (playerMatch[2] === 'rank-history') return mockRankHistory(player)
    if (playerMatch[2] === 'activity') return mockActivity(player)
    return mockMatches(player, query)
  }

  // Player-scoped champion aggregate: reuse the global build payload so the
  // page renders; the numbers just read as the player's sample.
  const playerChampionMatch = path.match(/^\/truemains\/[^/]+\/champions\/(\d+)(?:\/(matchups|performance))?$/)
  if (playerChampionMatch) {
    const id = Number(playerChampionMatch[1])
    const sub = playerChampionMatch[2]
    let payload: unknown = null
    if (sub === 'matchups') payload = await mockMatchups(id)
    else if (sub === 'performance') {
      payload = mockPlayerPerformance(
        id,
        typeof query.position === 'string' && query.position ? query.position : null,
        typeof query.patch === 'string' && query.patch ? query.patch : null,
      )
    }
    // Player-scoped route: always the truemain population, matching the real
    // page — it renders no toggle, because its scope is already one account.
    else payload = await mockChampionDetail(id, undefined, undefined, true)
    if (payload === null) throw createError({ statusCode: 404, statusMessage: 'No data (dev mock)' })
    // "All positions" (#2158): the same sample, labelled as the backend labels it.
    if (query.position === 'ALL' && sub !== 'performance') return { ...(payload as object), position: 'ALL' }
    return payload
  }

  return undefined
}
