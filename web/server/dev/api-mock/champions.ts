// Dev API mock — Champion list, directory, tier list, overview, detail (builds, runes), trend and scaling.
// Mounted through `server/dev/api-mock.ts`; see its header.

import type { BuildRunePageReadModel, ChampionBuildReadModel, ChampionDirectoryPageReadModel, ChampionOverviewReadModel, ChampionResponse, ChampionScalingResponse, ChampionSummaryReadModel, ChampionTierListReadModel, ChampionTrendReadModel } from '#shared/contract/api'
import type { ChampionDirectorySort } from '#shared/types/champion-directory'
import { CHAMPION_DIRECTORY_SORTS } from '#shared/types/champion-directory'
import { pageParams } from './players'
import type { ChampionSeed } from './seeds'
import { ARCHETYPES, CHAMPION_SEEDS, STAT_SHARDS, STYLE_PERKS, latestShortPatch, mulberry32, round3, seedsById, trendPatches } from './seeds'

// ─── Champion list ───────────────────────────────────────────────────────────

// Total games in the per-position sample pool — sized so pick rates translate
// into a few hundred to a few thousand games per row.
const POOL_GAMES = 42_000

// A fixture ranking, not the backend's tier formula: within each lane the
// most picked champions sit highest, in five equal tiers.
const MOCK_TIERS = ['S', 'A', 'B', 'C', 'D'] as const

// Two thin off-role lines on top, so the directory shows what #2724 is about: a
// flattering raw win rate on few games, which the win-rate sort and colour read
// through the shrunk rate, and a pick rate under 1% (Annie's under 0.1%).
const FRINGE_LINES = [
  { id: 1, position: 'TOP', archetype: 'mage', keystone: 8229, secondaryStyle: 8300, games: 15, wins: 10 },
  { id: 166, position: 'TOP', archetype: 'marksman', keystone: 8008, secondaryStyle: 8300, games: 140, wins: 84 },
] as const

// `ChampionTier:WinRateShrinkageGames`, the backend's default.
const WIN_RATE_SHRINKAGE_GAMES = 100

export async function mockChampionSummaries(): Promise<ChampionSummaryReadModel[]> {
  const patch = await latestShortPatch()

  const rowsByPosition = new Map<string, ChampionSeed[]>()
  for (const s of CHAMPION_SEEDS) {
    const bucket = rowsByPosition.get(s.position) ?? []
    bucket.push(s)
    rowsByPosition.set(s.position, bucket)
  }

  const banRateById = new Map(CHAMPION_SEEDS.map(s => [s.id, Math.min(0.85, s.pr * 2.5)]))
  const scoreById = new Map<number, number>()
  const tierById = new Map<number, string>()
  for (const rows of rowsByPosition.values()) {
    const ranked = [...rows].sort((a, b) => b.pr - a.pr)
    ranked.forEach((seed, i) => {
      scoreById.set(seed.id, 1 - i / Math.max(1, ranked.length - 1))
      tierById.set(seed.id, MOCK_TIERS[Math.min(MOCK_TIERS.length - 1, Math.floor((i / ranked.length) * MOCK_TIERS.length))]!)
    })
  }

  const seeded = CHAMPION_SEEDS.map((s) => {
    const rng = mulberry32(s.id * 31 + s.position.length)
    const games = Math.max(120, Math.round(s.pr * POOL_GAMES * (0.9 + rng() * 0.2)))
    const archetype = ARCHETYPES[s.archetype]
    return {
      championId: s.id,
      games,
      wins: Math.round(games * s.wr),
      winRate: round3(s.wr),
      pickRate: round3(s.pr),
      lanePlayRate: round3(0.7 + rng() * 0.29),
      trueMainCount: Math.max(3, Math.round(games / 55)),
      // The active patch always has ban data (#920).
      banRate: round3(banRateById.get(s.id) ?? 0),
      tier: tierById.get(s.id) ?? 'B',
      tierScore: round3(scoreById.get(s.id) ?? 0),
      position: s.position,
      patchVersion: patch,
      lastUpdatedAtUtc: new Date().toISOString(),
      topBuild: {
        firstItemId: archetype.items[0]!,
        primaryKeystoneId: s.keystone,
        secondaryStyleId: s.secondaryStyle,
        itemPath: [...archetype.items.slice(0, 4), archetype.boots[0]!],
      },
    }
  })

  const fringe: typeof seeded = FRINGE_LINES.map((line) => {
    const archetype = ARCHETYPES[line.archetype]
    return {
      ...seeded[0]!,
      championId: line.id,
      games: line.games,
      wins: line.wins,
      winRate: round3(line.wins / line.games),
      pickRate: Math.round(line.games / POOL_GAMES * 1e5) / 1e5,
      trueMainCount: 1,
      banRate: 0.012,
      tier: 'D',
      tierScore: 0,
      position: line.position,
      topBuild: {
        firstItemId: archetype.items[0]!,
        primaryKeystoneId: line.keystone,
        secondaryStyleId: line.secondaryStyle,
        itemPath: [...archetype.items.slice(0, 4), archetype.boots[0]!],
      },
    }
  })

  // Shrunk toward the lane's own win rate, as `ChampionTierCalculator` does.
  const rows = [...seeded, ...fringe]
  const prior = new Map<string, number>()
  for (const position of new Set(rows.map(row => row.position))) {
    const lane = rows.filter(row => row.position === position)
    prior.set(position, lane.reduce((sum, row) => sum + row.wins, 0) / lane.reduce((sum, row) => sum + row.games, 0))
  }
  return rows.map(row => ({
    ...row,
    shrunkWinRate: round3((row.wins + WIN_RATE_SHRINKAGE_GAMES * prior.get(row.position)!)
      / (row.games + WIN_RATE_SHRINKAGE_GAMES)),
  }))
}

// Champion directory page (#1734), mirroring GET /champions/directory: the
// summaries above narrowed by lane and champion, ordered with the backend's
// rules (`ChampionDirectoryOrdering` — descending is strongest first, a null
// ban rate and an unknown tier stay last both ways, the same tie-breakers) and
// paged. The fixture ignores patch, elo and population like `/champions` does.
const DIRECTORY_TIER_ORDER = ['S', 'A', 'B', 'C', 'D']

export async function mockChampionDirectory(query: Record<string, unknown>): Promise<ChampionDirectoryPageReadModel> {
  const summaries = await mockChampionSummaries()
  const { page, pageSize } = pageParams(query, 50, 100)
  const position = typeof query.position === 'string' ? query.position : null
  const championId = Number.parseInt(String(query.championId ?? ''), 10) || null
  const sort = typeof query.sort === 'string' && (CHAMPION_DIRECTORY_SORTS as readonly string[]).includes(query.sort)
    ? query.sort as ChampionDirectorySort
    : 'pickRate'
  const sign = query.order === 'asc' ? 1 : -1

  const tierRank = (tier: string) => {
    const index = DIRECTORY_TIER_ORDER.indexOf(tier)
    return index < 0 ? DIRECTORY_TIER_ORDER.length : index
  }
  const primary = (a: ChampionSummaryReadModel, b: ChampionSummaryReadModel): number => {
    switch (sort) {
      case 'winRate': return sign * (a.shrunkWinRate - b.shrunkWinRate) || sign * (a.winRate - b.winRate)
      case 'games': return sign * (a.games - b.games)
      case 'banRate':
        return Number(a.banRate === null) - Number(b.banRate === null)
          || sign * ((a.banRate ?? 0) - (b.banRate ?? 0))
      case 'tier':
        return Number(tierRank(a.tier) === DIRECTORY_TIER_ORDER.length) - Number(tierRank(b.tier) === DIRECTORY_TIER_ORDER.length)
          || -sign * (tierRank(a.tier) - tierRank(b.tier))
          || sign * (a.tierScore - b.tierScore)
      default: return sign * (a.pickRate - b.pickRate)
    }
  }

  const lines = summaries
    .filter(line => !position || line.position === position)
    .filter(line => !championId || line.championId === championId)
    .sort((a, b) => primary(a, b)
      || b.pickRate - a.pickRate
      || b.games - a.games
      || a.championId - b.championId
      || (a.position < b.position ? -1 : a.position > b.position ? 1 : 0))

  const start = (page - 1) * pageSize
  return {
    rows: lines.slice(start, start + pageSize),
    page,
    pageSize,
    total: lines.length,
    patchVersion: summaries[0]?.patchVersion ?? await latestShortPatch(),
  }
}

// Tier list (`GET /champions/tierlist`): the summaries above grouped by their
// per-lane tier, narrowed to one lane when asked. Like the directory, the
// fixture ignores patch, elo and population.
export async function mockChampionTierList(query: Record<string, unknown>): Promise<ChampionTierListReadModel> {
  const summaries = await mockChampionSummaries()
  const position = typeof query.position === 'string' ? query.position : null
  const lines = summaries.filter(line => !position || line.position === position)
  const tiers = DIRECTORY_TIER_ORDER
    .map(tier => ({
      tier,
      entries: lines
        .filter(line => line.tier === tier)
        .sort((a, b) => b.tierScore - a.tierScore)
        .map(line => ({
          championId: line.championId,
          position: line.position,
          games: line.games,
          winRate: line.winRate,
          pickRate: line.pickRate,
          banRate: line.banRate,
        })),
    }))
    .filter(group => group.entries.length > 0)
  return {
    patchVersion: summaries[0]?.patchVersion ?? await latestShortPatch(),
    position,
    tiers,
  }
}

// Homepage overview (#972): a small, pre-sorted slice of the summaries above
// plus the true games-analyzed total, mirroring GET /champions/overview.
// mockChampionSummaries() already represents every ranked row (no
// below-floor/position-less rows exist in this fixture), so summing its games
// is the same "true total" the real endpoint computes from the unfiltered
// aggregate groups.
const OVERVIEW_DEFAULT_LIMIT = 8
const OVERVIEW_MAX_LIMIT = 20

export async function mockChampionOverview(query: Record<string, unknown>): Promise<ChampionOverviewReadModel> {
  const summaries = await mockChampionSummaries()
  const patch = summaries[0]?.patchVersion ?? await latestShortPatch()

  const requestedLimit = Number.parseInt(String(query.limit ?? ''), 10)
  const limit = Number.isFinite(requestedLimit) && requestedLimit > 0
    ? Math.min(requestedLimit, OVERVIEW_MAX_LIMIT)
    : OVERVIEW_DEFAULT_LIMIT

  const tierRank: Record<string, number> = { S: 0, A: 1, B: 2, C: 3, D: 4 }
  const topRows = [...summaries]
    .sort((a, b) =>
      (tierRank[a.tier] ?? 5) - (tierRank[b.tier] ?? 5)
      || b.games - a.games)
    .slice(0, limit)
    .map(s => ({
      championId: s.championId,
      position: s.position,
      tier: s.tier,
      games: s.games,
      winRate: s.winRate,
      pickRate: s.pickRate,
      banRate: s.banRate,
    }))

  return {
    patchVersion: patch,
    // The mock holds one patch, so its "lifetime" total is that patch's — faking a
    // deeper history would only move a number nothing in dev reads twice.
    gamesAnalyzed: summaries.reduce((acc, s) => acc + s.games, 0),
    topRows,
  }
}

// ─── Champion detail (builds) ────────────────────────────────────────────────

export function runePage(
  s: ChampionSeed,
  keystone: number,
  games: number,
  pickRate: number,
  winRate: number,
  rng: () => number,
): BuildRunePageReadModel {
  const primary = STYLE_PERKS[s.primaryStyle]!
  const secondary = STYLE_PERKS[s.secondaryStyle]!
  const pick = (row: number[]) => row[Math.floor(rng() * row.length)]!
  // Two secondary perks from two distinct rows, as the game enforces: pick a
  // first row, then offset by 1-2 (mod 3) so the second can never collide.
  const secondaryRows = [secondary[1], secondary[2], secondary[3]] as const
  const firstRow = Math.floor(rng() * 3)
  const secondRow = (firstRow + 1 + Math.floor(rng() * 2)) % 3
  return {
    primaryStyleId: s.primaryStyle,
    primaryKeystoneId: keystone,
    primaryPerk1Id: pick(primary[1]),
    primaryPerk2Id: pick(primary[2]),
    primaryPerk3Id: pick(primary[3]),
    secondaryStyleId: s.secondaryStyle,
    secondaryPerk1Id: pick(secondaryRows[firstRow]!),
    secondaryPerk2Id: pick(secondaryRows[secondRow]!),
    statOffense: STAT_SHARDS.offense[Math.floor(rng() * 3)]!,
    statFlex: STAT_SHARDS.flex[Math.floor(rng() * 3)]!,
    statDefense: STAT_SHARDS.defense[Math.floor(rng() * 3)]!,
    games,
    pickRate: round3(pickRate),
    winRate: round3(winRate),
  }
}

function makeBuild(s: ChampionSeed, variant: 0 | 1, totalGames: number): ChampionBuildReadModel {
  const rng = mulberry32(s.id * 97 + variant * 13)
  const archetype = ARCHETYPES[s.archetype]
  const primary = STYLE_PERKS[s.primaryStyle]!
  const keystone = variant === 0 ? s.keystone : primary[0].find(k => k !== s.keystone) ?? s.keystone
  // The dominant build owns ~2/3 of the sample, the alternate the rest.
  const share = variant === 0 ? 0.62 + rng() * 0.08 : 0.2 + rng() * 0.08
  const games = Math.round(totalGames * share)
  const wr = s.wr + (variant === 0 ? 0.004 : -0.011) + rng() * 0.01
  // The alternate build leads with a different first item so the tabs differ.
  const items = variant === 0 ? archetype.items : [archetype.items[1]!, archetype.items[0]!, ...archetype.items.slice(2)]

  const itemSet = (itemIds: number[], shareOf: number, wrDelta: number) => ({
    itemIds,
    games: Math.max(15, Math.round(games * shareOf)),
    pickRate: round3(shareOf),
    winRate: round3(Math.min(0.62, Math.max(0.42, wr + wrDelta))),
  })

  const spellSet = (spells: readonly [number, number], shareOf: number, wrDelta: number) => ({
    spell1Id: spells[0],
    spell2Id: spells[1],
    games: Math.max(15, Math.round(games * shareOf)),
    pickRate: round3(shareOf),
    winRate: round3(Math.min(0.62, Math.max(0.42, wr + wrDelta))),
  })

  const skillSet = (sequence: string[], shareOf: number, wrDelta: number) => ({
    sequence,
    games: Math.max(15, Math.round(games * shareOf)),
    pickRate: round3(shareOf),
    winRate: round3(Math.min(0.62, Math.max(0.42, wr + wrDelta))),
  })

  return {
    firstItemId: items[0]!,
    primaryKeystoneId: keystone,
    games,
    pickRate: round3(share),
    winRate: round3(wr),
    core: {
      itemPath: itemSet(items.slice(0, 4), 0.34, 0.006),
      boots: itemSet([archetype.boots[0]!], 0.71, 0.003),
      starterItems: itemSet(archetype.starterItems, 0.83, 0),
      summonerSpells: spellSet(archetype.spells, 0.88, 0.002),
      skillOrder: skillSet(archetype.skillOrders[0]!, 0.76, 0.004),
      runePage: runePage(s, keystone, Math.round(games * 0.55), 0.55, wr + 0.005, mulberry32(s.id * 7 + variant)),
    },
    // The dominant option first, then its alternatives — the shape the API
    // actually returns (a variations list opens on the same option the core
    // block shows, at its own pickrate). The mock listed only the alternatives,
    // which meant no fixture could ever reach the multi-option branch the
    // panel renders (#1466). Summoner spells are left with one option clearing
    // the 10% floor on purpose: that is the settled category whose card the
    // panel is supposed to drop.
    variations: {
      boots: [
        itemSet([archetype.boots[0]!], 0.71, 0.003),
        itemSet([archetype.boots[1]!], 0.22, -0.008),
      ],
      starterItems: [
        itemSet(archetype.starterItems, 0.83, 0),
        itemSet([archetype.starterItems[0]!], 0.11, -0.004),
      ],
      summonerSpells: [
        spellSet(archetype.spells, 0.88, 0.002),
        spellSet(archetype.altSpells, 0.09, -0.006),
      ],
      skillOrder: [
        skillSet(archetype.skillOrders[0]!, 0.76, 0.004),
        skillSet(archetype.skillOrders[1]!, 0.18, -0.005),
      ],
    },
    buildTree: [
      {
        itemId: items[0]!,
        games,
        wins: Math.round(games * wr),
        pickRate: round3(share),
        children: [1, 2].map(i => ({
          itemId: items[i]!,
          games: Math.round(games * (i === 1 ? 0.55 : 0.3)),
          wins: Math.round(games * (i === 1 ? 0.55 : 0.3) * wr),
          pickRate: round3(i === 1 ? 0.55 : 0.3),
          children: [{
            itemId: items[i + 2]!,
            games: Math.round(games * 0.2),
            wins: Math.round(games * 0.2 * wr),
            pickRate: round3(0.36),
            children: [],
          }],
        })),
      },
    ],
    runePages: [
      runePage(s, keystone, Math.round(games * 0.55), 0.55, wr + 0.005, mulberry32(s.id * 7 + variant)),
      runePage(s, keystone, Math.round(games * 0.24), 0.24, wr - 0.009, mulberry32(s.id * 11 + variant)),
    ],
  }
}

// Share of all-rank games each tier holds, ascending — fixture shares for the
// dev mock's rank select (issue #526). A bare tier reads its own
// share; a `<TIER>_PLUS` filter sums that tier and every tier above it; `ALL`
// (or any unrecognised value) is the full pool. Weights sum to 1.
const ELO_TIER_WEIGHTS: Array<{ tier: string, weight: number }> = [
  { tier: 'IRON', weight: 0.04 },
  { tier: 'BRONZE', weight: 0.13 },
  { tier: 'SILVER', weight: 0.20 },
  { tier: 'GOLD', weight: 0.20 },
  { tier: 'PLATINUM', weight: 0.17 },
  { tier: 'EMERALD', weight: 0.14 },
  { tier: 'DIAMOND', weight: 0.09 },
  { tier: 'MASTER', weight: 0.02 },
  { tier: 'GRANDMASTER', weight: 0.007 },
  { tier: 'CHALLENGER', weight: 0.003 },
]

function resolveEloSlice(filter: string | undefined): { bracket: string, fraction: number } {
  if (!filter || filter.toUpperCase() === 'ALL') return { bracket: 'ALL', fraction: 1 }
  const upper = filter.toUpperCase()
  const andAbove = upper.endsWith('_PLUS')
  const tier = andAbove ? upper.slice(0, -'_PLUS'.length) : upper
  const index = ELO_TIER_WEIGHTS.findIndex(entry => entry.tier === tier)
  if (index < 0) return { bracket: 'ALL', fraction: 1 }
  const included = andAbove ? ELO_TIER_WEIGHTS.slice(index) : [ELO_TIER_WEIGHTS[index]!]
  const fraction = included.reduce((sum, entry) => sum + entry.weight, 0)
  return { bracket: andAbove ? `${tier}_PLUS` : tier, fraction }
}

export async function mockChampionDetail(
  id: number,
  position: string | undefined,
  eloBracket: string | undefined,
  truemainsOnly: boolean,
): Promise<ChampionResponse | null> {
  const s = seedsById.get(id)
  if (!s) return null
  // Mirror the backend: a filtered slice for a lane the champion doesn't play
  // is a 404, and the client falls back to the default (unfiltered) slice.
  if (position && position !== s.position) return null
  const patch = await latestShortPatch()
  const rng = mulberry32(s.id * 31 + s.position.length)
  const allGames = Math.max(120, Math.round(s.pr * POOL_GAMES * (0.9 + rng() * 0.2)))

  // Scope the slice to the requested tier(s): ALL keeps the full pool, a tier
  // (or tier-and-above) takes its share so the rank select visibly changes.
  const { bracket, fraction } = resolveEloSlice(eloBracket)
  // Widening past the mains is a strict superset, so the fixture grows rather
  // than shifts — enough for the toggle to visibly do something in mock mode.
  // The real multiplier measured on production is ~4.3x.
  const populationFactor = truemainsOnly ? 1 : 4.3
  const totalGames = Math.round(allGames * fraction * populationFactor)
  return {
    championId: s.id,
    patch,
    position: s.position,
    eloBracket: bracket,
    // `fraction` is exactly the share of all-rank games this slice covers —
    // the same definition the real backend uses for eloCoverage.
    eloCoverage: fraction,
    minSampleMet: totalGames >= 20,
    totalGames,
    totalWins: Math.round(totalGames * s.wr),
    builds: [makeBuild(s, 0, totalGames), makeBuild(s, 1, totalGames)],
  }
}

// ─── Champion insight endpoints ──────────────────────────────────────────────

export async function mockTrend(id: number): Promise<ChampionTrendReadModel | null> {
  const s = seedsById.get(id)
  if (!s) return null
  const latest = await latestShortPatch()
  const rng = mulberry32(s.id * 131)
  return {
    championId: s.id,
    position: s.position,
    // trendPatches returns oldest → newest. Ban history cannot be backfilled
    // (#920), so the mock stages the real shape the frontend has to survive: the
    // older half of the series carries a null banRate and only the recent patches
    // have data. That is what makes the trend chart's ban panel testable both
    // ways without a backend.
    points: trendPatches(latest, 6).map((patch, index, all) => ({
      patch,
      winRate: round3(s.wr + (rng() - 0.5) * 0.03),
      pickRate: round3(Math.max(0.004, s.pr + (rng() - 0.5) * 0.02)),
      banRate: index < all.length - 3
        ? null
        : round3(Math.min(0.85, s.pr * 2.5 + (rng() - 0.5) * 0.04)),
      games: Math.round(s.pr * POOL_GAMES * (0.8 + rng() * 0.4)),
    })),
  }
}

// How win rate slopes with game length per archetype: marksmen/mages scale
// up, assassins/junglers peak early, the rest stay flat-ish.
const SCALING_SLOPE: Record<keyof typeof ARCHETYPES, number> = {
  marksman: 0.05, mage: 0.03, fighter: 0.005, assassin: -0.045,
  tank: 0.015, enchanter: 0.02, jungler: -0.03,
}

export async function mockScaling(id: number): Promise<ChampionScalingResponse | null> {
  const s = seedsById.get(id)
  if (!s) return null
  const rng = mulberry32(s.id * 307)
  const slope = SCALING_SLOPE[s.archetype]
  const labels = ['< 25 min', '25–30 min', '30–35 min', '35–40 min', '40+ min']
  const buckets = labels.map((label, bucket) => ({
    bucket,
    label,
    games: Math.round(s.pr * POOL_GAMES * [0.22, 0.28, 0.24, 0.16, 0.1][bucket]!),
    winRate: round3(s.wr + slope * (bucket - 2) + (rng() - 0.5) * 0.012),
  }))
  return {
    championId: s.id,
    position: s.position,
    patch: await latestShortPatch(),
    buckets,
    scalingIndex: round3(buckets[4]!.winRate - buckets[0]!.winRate),
  }
}
