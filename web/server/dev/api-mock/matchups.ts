// Dev API mock — Matchups, duo and trio synergies, and the player-scoped performance score.
// Mounted through `server/dev/api-mock.ts`; see its header.

import type { ChampionMatchupEntry, ChampionMatchupsResponse, ChampionSynergiesResponse, ChampionSynergyEntry, ChampionTrioSynergiesResponse, ChampionTrioSynergyEntry, PerformanceComponentKind, PlayerChampionPerformanceResponse } from '#shared/contract/api'
import { performanceComponentKindValues } from '#shared/contract/api'
import { CHAMPION_SEEDS, latestShortPatch, mulberry32, round3, seedsById } from './seeds'

export async function mockMatchups(id: number): Promise<ChampionMatchupsResponse | null> {
  const s = seedsById.get(id)
  if (!s) return null
  const rng = mulberry32(s.id * 601)
  const opponents = CHAMPION_SEEDS.filter(o => o.position === s.position && o.id !== s.id)
  return {
    championId: s.id,
    position: s.position,
    patch: await latestShortPatch(),
    matchups: withMatchupShares(opponents.map((o) => {
      const games = Math.round(40 + rng() * 360)
      const winRate = round3(Math.min(0.6, Math.max(0.4, 0.5 + (s.wr - o.wr) * 1.6 + (rng() - 0.5) * 0.07)))
      // Lane outcome (#919). Only *decided* lanes count, so the sample is always a
      // fraction of `games`; every third opponent is left undecided so the panel's
      // dash path is reachable without a backend. Lane WR tracks game WR loosely —
      // winning lane usually helps — but deliberately not exactly, since the whole
      // point of the column is that the two can disagree.
      const decidedLaneGames = o.id % 3 === 0 ? 0 : Math.round(games * (0.4 + rng() * 0.3))
      const laneWinRate = decidedLaneGames === 0
        ? null
        : round3(Math.min(0.75, Math.max(0.25, winRate + (rng() - 0.5) * 0.18)))
      // Gold gap at 15 (#976), on its own sample and not a slice of the decided
      // lanes: it counts every *judged* lane, evens included, so it is larger than
      // `decidedLaneGames` and survives an opponent whose lanes never decided.
      // Every fifth opponent has no measured gap and every seventh only a handful,
      // so the verdict strip's two shortfall states are both reachable without a
      // backend; the gap itself spans all five bands, which is what the strip is for.
      const goldDiffLaneGames = o.id % 5 === 0
        ? 0
        : o.id % 7 === 0
          ? Math.round(2 + rng() * 6)
          : Math.round(games * (0.5 + rng() * 0.3))
      const averageGoldDiffAt15 = goldDiffLaneGames === 0
        ? null
        : Math.round((s.wr - o.wr) * 9000 + (rng() - 0.5) * 320)
      // XP rides on the same sample but deliberately not on the same sign every
      // time (#1111): roughly a third of matchups get a gap pointing the other
      // way, so the "gold ahead, XP behind" reading the pair exists for is
      // reachable without a backend.
      const averageXpDiffAt15 = averageGoldDiffAt15 === null
        ? null
        : Math.round(averageGoldDiffAt15 * (o.id % 3 === 0 ? -0.4 : 0.55) + (rng() - 0.5) * 260)
      return {
        opponentChampionId: o.id,
        games,
        wins: Math.round(games * winRate),
        winRate,
        laneWinRate,
        decidedLaneGames,
        averageGoldDiffAt15,
        goldDiffLaneGames,
        averageXpDiffAt15,
        xpDiffLaneGames: goldDiffLaneGames,
      }
    })),
  }
}

/**
 * Fills in the two fields the panel ranks on: `playRate` needs the field's total,
 * and the bounds a margin that narrows as the sample grows, so the best/worst
 * lists favour a well-sampled matchup over a lucky small one, as the real ones do.
 */
function withMatchupShares(
  rows: Omit<ChampionMatchupEntry, 'playRate' | 'winRateLowerBound' | 'winRateUpperBound'>[],
): ChampionMatchupEntry[] {
  const total = rows.reduce((sum, row) => sum + row.games, 0)
  return rows.map((row) => {
    const winRate = row.games === 0 ? 0 : row.wins / row.games
    const margin = 1 / Math.sqrt(Math.max(1, row.games))
    return {
      ...row,
      playRate: total === 0 ? 0 : round3(row.games / total),
      winRateLowerBound: round3(Math.max(0, winRate - margin)),
      winRateUpperBound: round3(Math.min(1, winRate + margin)),
    }
  })
}

// Synergy mocks (#922). The panel ranks on observed *minus* expected, so the
// mock builds the numbers in that direction: an expected rate blended from the
// marginals, plus a drawn synergy. Ranking by raw win rate then gives a visibly
// different order, which is what makes the mock useful for eyeballing the panel.
const SYNERGY_COHORT_WIN_RATE = 0.52

function expectedWinRate(selfWinRate: number, allyWinRates: number[]): number {
  const rates = [selfWinRate, ...allyWinRates]
  return rates.reduce((sum, rate) => sum + rate, 0) / rates.length
}

// Deterministic slivers that stage the panel's two threshold-driven empty
// states (#1878) without hunting for a thin champion. Every other draw clears
// the floors, so without these neither notice is reachable locally:
// - a champion whose id is divisible by 13 (Ryze, Graves, Lulu, Viego) has no
//   teammate past the shared-games floor, so the partner list comes back empty;
// - a duo whose two ids sum to a multiple of 5 (e.g. Aatrox + Lee Sin) is too
//   thin to split: the pair clears its own floor, no third pick clears the trio's.
// Neither overlaps the player performance panel's sliver (ids divisible by 11).
function isThinSynergyChampion(id: number): boolean {
  return id % 13 === 0
}

function isThinTrioDuo(id: number, partner: number): boolean {
  return (id + partner) % 5 === 0
}

/** A sample drawn strictly under `floor` games (and at least one). */
function underFloor(draw: number, floor: number): number {
  return 1 + Math.floor(draw * (floor - 1))
}

export async function mockSynergies(
  id: number,
  partnerPosition?: string,
): Promise<ChampionSynergiesResponse | null> {
  const s = seedsById.get(id)
  if (!s) return null

  const rng = mulberry32(s.id * 977)
  const championGames = Math.round(600 + rng() * 2400)
  const minGames = 20

  const thin = isThinSynergyChampion(s.id)

  const partners: ChampionSynergyEntry[] = CHAMPION_SEEDS
    .filter(p => p.position !== s.position && (!partnerPosition || p.position === partnerPosition))
    .map((p) => {
      const draw = rng()
      const games = thin ? underFloor(draw, minGames) : Math.round(15 + draw * 180)
      const baselineGames = games + Math.round(200 + rng() * 900)
      const baselineWinRate = round3(SYNERGY_COHORT_WIN_RATE + (p.wr - 0.5) * 0.8)
      const expected = expectedWinRate(s.wr, [baselineWinRate])
      const synergy = round3((rng() - 0.45) * 0.11)
      const winRate = round3(Math.min(0.85, Math.max(0.15, expected + synergy)))
      return {
        partnerChampionId: p.id,
        partnerPosition: p.position,
        games,
        wins: Math.round(games * winRate),
        winRate,
        playRate: round3(games / championGames),
        partnerBaselineGames: baselineGames,
        partnerBaselineWinRate: baselineWinRate,
        expectedWinRate: round3(expected),
        synergy: round3(winRate - expected),
      }
    })
    .filter(p => p.games >= minGames)
    .sort((a, b) => b.synergy - a.synergy)

  return {
    championId: s.id,
    position: s.position,
    patch: await latestShortPatch(),
    partnerPosition: partnerPosition ?? null,
    minGames,
    championGames,
    championWinRate: round3(s.wr),
    cohortWinRate: SYNERGY_COHORT_WIN_RATE,
    partners,
  }
}

export async function mockTrioSynergies(
  id: number,
  partner: number,
  partnerPosition: string,
): Promise<ChampionTrioSynergiesResponse | null> {
  const s = seedsById.get(id)
  const p = seedsById.get(partner)
  if (!s || !p) return null

  const rng = mulberry32(s.id * 31 + partner)
  const minGames = 12
  const thin = isThinTrioDuo(s.id, p.id)
  // A thin duo still clears the pair floor (20) but stays small enough that
  // spreading it over every third pick leaves none at the trio floor.
  const pairGames = Math.round(20 + rng() * (thin ? 20 : 160))
  const pairWinRate = round3(0.5 + (rng() - 0.5) * 0.12)
  const partnerBaselineWinRate = round3(SYNERGY_COHORT_WIN_RATE + (p.wr - 0.5) * 0.8)

  // Every completion is drawn from the duo's games, so its sample can never
  // exceed pairGames — the ceiling the panel's copy talks about.
  const completions: ChampionTrioSynergyEntry[] = CHAMPION_SEEDS
    .filter(t => t.position !== s.position && t.position !== partnerPosition)
    .map((t) => {
      const draw = rng()
      const games = thin ? underFloor(draw, minGames) : Math.round(pairGames * (0.2 + draw * 0.6))
      const baselineWinRate = round3(SYNERGY_COHORT_WIN_RATE + (t.wr - 0.5) * 0.8)
      const expected = expectedWinRate(s.wr, [partnerBaselineWinRate, baselineWinRate])
      const winRate = round3(Math.min(0.9, Math.max(0.1, expected + (rng() - 0.45) * 0.14)))
      return {
        championId: t.id,
        position: t.position,
        games,
        wins: Math.round(games * winRate),
        winRate,
        baselineGames: games + Math.round(300 + rng() * 900),
        baselineWinRate,
        expectedWinRate: round3(expected),
        synergy: round3(winRate - expected),
      }
    })
    .filter(t => t.games >= minGames)
    .sort((a, b) => b.synergy - a.synergy)

  return {
    championId: s.id,
    position: s.position,
    partnerChampionId: p.id,
    partnerPosition,
    patch: await latestShortPatch(),
    minGames,
    pairGames,
    pairWins: Math.round(pairGames * pairWinRate),
    pairWinRate,
    completions,
  }
}

/**
 * Player-scoped performance score (#918). Mirrors the real payload's shape and
 * its two honest states: a champion the fixture treats as thinly played comes
 * back with the counts and every average null, everything else with a full
 * breakdown. The weights below are the backend's own role profiles
 * (docs/performance-score.md) so the panel orders its rows exactly as it will
 * against the real API; the *values* are deterministic noise, not a
 * re-implementation of the scorer.
 */
export function mockPlayerPerformance(
  id: number,
  position: string | null,
  patch: string | null,
): PlayerChampionPerformanceResponse {
  const s = seedsById.get(id)
  const lane = (position ?? s?.position ?? 'MIDDLE').toUpperCase()
  const rng = mulberry32(id * 977 + lane.length * 31)

  const minGames = 5
  const window = 20
  // A deterministic sliver of champions reads as under-sampled so the empty
  // state is reachable without hunting for a real thin account.
  const games = id % 11 === 0 ? id % minGames : 6 + Math.floor(rng() * (window - 6))

  const base: PlayerChampionPerformanceResponse = {
    championId: id,
    position: position ?? null,
    patch: patch ?? null,
    games,
    minGames,
    window,
    averageScore: null,
    bestScore: null,
    worstScore: null,
    topOfTeamRate: null,
    components: [],
  }

  if (games < minGames) return base

  // Backend role profiles, in performanceComponentKindValues order.
  const WEIGHTS: Record<string, number[]> = {
    TOP: [20, 19, 16, 7, 14, 5, 12, 7],
    JUNGLE: [18, 18, 14, 7, 14, 7, 12, 10],
    MIDDLE: [20, 20, 18, 7, 14, 5, 10, 6],
    BOTTOM: [20, 15, 20, 7, 16, 4, 10, 8],
    UTILITY: [18, 28, 7, 4, 5, 24, 8, 6],
  }
  const weights = WEIGHTS[lane] ?? WEIGHTS.MIDDLE!

  const components = performanceComponentKindValues.map((kind: PerformanceComponentKind, i) => {
    const weight = weights[i]!
    // MidGame is the component most often absent (short games), so it gets the
    // smaller sample — the "n/N games" note has to be reachable in mock mode.
    const componentGames = kind === 'MidGame'
      ? Math.max(1, Math.round(games * 0.6))
      : kind === 'Laning'
        ? Math.max(1, Math.round(games * 0.85))
        : games
    return {
      kind,
      weight,
      value: weight === 0 ? null : round3(0.35 + rng() * 0.5),
      games: weight === 0 ? 0 : componentGames,
    }
  })

  const averageScore = Math.round((45 + rng() * 35) * 10) / 10
  return {
    ...base,
    averageScore,
    bestScore: Math.min(100, Math.round(averageScore + 8 + rng() * 12)),
    worstScore: Math.max(0, Math.round(averageScore - 12 - rng() * 15)),
    topOfTeamRate: round3(0.1 + rng() * 0.35),
    components,
  }
}
