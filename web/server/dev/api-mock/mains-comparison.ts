// Dev API mock — Account-vs-mains head-to-head and its reserved thin-sample accounts.
// Mounted through `server/dev/api-mock.ts`; see its header.

import type { ChampionComparisonSideReadModel, ChampionMainsComparisonResponse, ProfileIdentityReadModel } from '#shared/contract/api'
import { isRiotIdOrSlug } from '#shared/utils/riot-id'
import { findPlayer } from './players'
import { mulberry32, round3, seedsById } from './seeds'

/**
 * Reserved Riot IDs that stage the mains-comparison `INSUFFICIENT_SAMPLE`
 * states (#868), keyed by lowercased tag line: type `Thin#PLAYER`,
 * `Thin#MAINS` or `Thin#BOTH` in the panel to put the account side, the mains
 * side, or both below `minGames`. No seeded player is named `Thin`, so these
 * never shadow a real mock account.
 */
const THIN_SAMPLE_ACCOUNTS: Record<string, { player: boolean, mains: boolean }> = {
  player: { player: true, mains: false },
  mains: { player: false, mains: true },
  both: { player: true, mains: true },
}

function thinSampleFixture(riotId: string): { identity: ProfileIdentityReadModel, player: boolean, mains: boolean } | null {
  const [gameName, tagLine] = riotId.trim().split(/[#-]/)
  if (gameName?.toLowerCase() !== 'thin' || !tagLine) return null
  const fixture = THIN_SAMPLE_ACCOUNTS[tagLine.toLowerCase()]
  if (!fixture) return null
  return {
    ...fixture,
    identity: { gameName: 'Thin', tagLine: tagLine.toUpperCase(), platformId: 'EUW1', profileIconId: 29, summonerLevel: 120 },
  }
}

/**
 * Account-vs-mains head-to-head (#528). Mirrors the backend's database-only
 * contract, including the parts that only differ in edge cases — a mock that
 * contradicts the contract is worse than none, because it makes a wrong
 * frontend look right locally:
 *
 * - A Riot ID that is not well-formed is a **400** (the controller validates
 *   before the service ever runs); a well-formed one we hold no player for is
 *   a **200** carrying `UNKNOWN_ACCOUNT`.
 * - `UNKNOWN_TARGET` keeps the `player` column populated — only the yardstick
 *   is missing. Every other field is derived rather than asserted, so the
 *   invariants the read model documents (`winRate = wins / games`,
 *   `sampleMet = games >= minGames`, `status` following from both sides)
 *   cannot drift out of the mock the way a hardcoded `status: 'OK'` did.
 * - The seeded players always clear the floor, so the `INSUFFICIENT_SAMPLE`
 *   notice is staged through the reserved {@link THIN_SAMPLE_ACCOUNTS} (#868).
 */
export async function mockMainsComparison(
  id: number,
  account: string | undefined,
  main: string | undefined,
  position: string | undefined,
  patch: string | undefined,
): Promise<ChampionMainsComparisonResponse | null> {
  const s = seedsById.get(id)
  if (!s) return null

  if (!account || !isRiotIdOrSlug(account)) {
    throw createError({ statusCode: 400, statusMessage: 'account must be a Riot ID of the form Name#TAG (dev mock)' })
  }
  if (main && !isRiotIdOrSlug(main)) {
    throw createError({ statusCode: 400, statusMessage: 'main must be a Riot ID of the form Name#TAG (dev mock)' })
  }

  const minGames = 5
  const base = {
    championId: id,
    // The endpoint echoes the *normalised* patch it resolved (major.minor), or
    // null when the caller pinned none.
    patch: patch ? patch.split('.').slice(0, 2).join('.') : null,
    position: position ?? null,
    minGames,
  }

  // The mock players are keyed on the `Name-TAG` slug; the endpoint takes the
  // typed `Name#TAG` form, so normalise before the lookup.
  const thin = thinSampleFixture(account)
  const player = thin ? null : findPlayer(account.replace('#', '-'))
  const playerIdentity = thin?.identity ?? player?.row.identity
  if (!playerIdentity) return { ...base, status: 'UNKNOWN_ACCOUNT', player: null, mains: null }

  const side = (seed: number, identity: ProfileIdentityReadModel | null, players: number, belowFloor = false): ChampionComparisonSideReadModel => {
    const rng = mulberry32(seed)
    // A thin side lands on 1..minGames-1 recorded games; one draw either way,
    // so the rest of the side's stats stay identical to the seeded ones.
    const roll = rng()
    const games = belowFloor
      ? 1 + Math.floor(roll * (minGames - 1))
      : 6 + Math.floor(roll * 60) + (players > 1 ? 200 : 0)
    const deaths = round3(3 + rng() * 3)
    const kills = round3(4 + rng() * 5)
    const assists = round3(4 + rng() * 5)
    const goldPerMin = Math.round(360 + rng() * 120)
    // Derive wins first, then the rate from it, so the rendered win rate always
    // agrees with the rendered W/games — the backend divides the same way.
    const wins = Math.round(games * (0.45 + rng() * 0.15))
    return {
      identity,
      players,
      games,
      wins,
      winRate: round3(wins / games),
      kills,
      deaths,
      assists,
      kda: round3((kills + assists) / deaths),
      csPerMin: round3(5.5 + rng() * 3),
      goldPerMin,
      // Mock games are a flat 30 minutes, so per-game gold follows the rate.
      goldPerGame: Math.round(goldPerMin * 30),
      sampleMet: games >= minGames,
    }
  }

  const playerSide = side(s.id * 907 + 11, playerIdentity, 1, thin?.player)

  // A named target we don't hold: the player column stays populated, matching
  // ChampionMainsComparisonQueryService — only the yardstick is missing.
  const target = main ? findPlayer(main.replace('#', '-')) : undefined
  if (main && !target) {
    return { ...base, status: 'UNKNOWN_TARGET', player: playerSide, mains: null }
  }

  const mainsSide = target
    ? side(s.id * 911 + 13, target.row.identity, 1, thin?.mains)
    : side(s.id * 919 + 17, null, 12, thin?.mains)

  return {
    ...base,
    status: playerSide.sampleMet && mainsSide.sampleMet ? 'OK' : 'INSUFFICIENT_SAMPLE',
    player: playerSide,
    mains: mainsSide,
  }
}
