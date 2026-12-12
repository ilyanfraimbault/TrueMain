// Dev API mock — Truemains leaderboard, search, personas, profiles, apex cutoffs, rank history and activity.
// Mounted through `server/dev/api-mock.ts`; see its header.

import type { ActivityMode, ApexCutoffsReadModel, DedicationReadModel, LeaderboardResponse, LeaderboardRowReadModel, PersonaAccountReadModel, PersonaReadModel, PersonaTagReadModel, ProfileReadModel, RankHistoryReadModel, SearchPlayerReadModel, SearchResponse, TruemainActivityBucketReadModel, TruemainActivityReadModel, TruemainActivitySeriesReadModel } from '#shared/contract/api'
import type { RegionSlug } from '#shared/types/leaderboard'
import { parseLeaderboardSort } from '#shared/utils/leaderboard-sort'
import { REGIONS } from '#shared/utils/region'
import { ARCHETYPES, CHAMPION_SEEDS, mulberry32, round3, seedsById } from './seeds'

// ─── Truemains leaderboard / search / profiles ──────────────────────────────

const NAME_PREFIXES = ['Kass', 'Vex', 'Luna', 'Drak', 'Zephyr', 'Nox', 'Aurel', 'Milo', 'Rift', 'Umbra', 'Iron', 'Swift', 'Crimson', 'Echo', 'Frost', 'Blaze', 'Storm', 'Nyx', 'Silver', 'Wisp']
const NAME_SUFFIXES = ['smith', 'walker', 'blade', 'main', 'senpai', 'fox', 'wolf', 'heart', 'strike', 'mind']

export interface MockPlayer {
  row: LeaderboardRowReadModel
  /** Dominant lane, used by the leaderboard position filter. */
  position: string
  nameTag: string
}

const DAY_MS = 24 * 60 * 60 * 1000
export const PLAYER_COUNT = 120

// The score card's three parts as fixtures: each part's share grows with its
// input, out of fixture maxima. Not the backend's DedicationScore formula — the
// card only needs a plausible breakdown that sums to the score.
const DEDICATION_PART_MAX = { playRate: 55, mastery: 30, masteryRank: 15 } as const

function clamp01(value: number): number {
  return Math.min(1, Math.max(0, value))
}

function mockDedication(
  championId: number,
  playRate: number,
  isOtp: boolean,
  championGames: number,
  recentGames: number,
  masteryPoints: number,
  masteryRank: number,
  daysSinceLastPlayed: number,
): DedicationReadModel {
  const shares = {
    playRate: clamp01(playRate),
    mastery: clamp01(masteryPoints / 3_000_000),
    masteryRank: masteryRank >= 1 ? 1 / masteryRank : 0,
  }
  const parts = (Object.keys(DEDICATION_PART_MAX) as (keyof typeof DEDICATION_PART_MAX)[]).map(key => ({
    key,
    points: round3(DEDICATION_PART_MAX[key] * shares[key]),
    maxPoints: DEDICATION_PART_MAX[key],
  }))
  const score = parts.reduce((sum, part) => sum + part.points, 0)

  return {
    score: Math.round(score * 10) / 10,
    championId,
    isOtp,
    playRate: round3(playRate),
    championGames,
    recentGames,
    masteryPoints,
    masteryRank,
    daysSinceLastPlayed,
    parts,
  }
}

function buildPlayers(): MockPlayer[] {
  const players: MockPlayer[] = []
  for (let i = 0; i < PLAYER_COUNT; i++) {
    const rng = mulberry32(i * 1013 + 7)
    const rank = i + 1
    const gameName = i === 0
      ? 'Sheiden'
      : `${NAME_PREFIXES[i % NAME_PREFIXES.length]}${NAME_SUFFIXES[Math.floor(i / NAME_PREFIXES.length) % NAME_SUFFIXES.length]}`
    const tagLine = i === 0 ? '1234' : String(1000 + Math.floor(rng() * 9000))
    const region: RegionSlug = i === 0 ? 'europe' : (['europe', 'europe', 'americas', 'americas', 'korea'] as const)[i % 5]!

    // Monotonic ladder: Challenger → GM → Master → Diamond as rank grows.
    const lp = i === 0
      ? 1247
      : Math.max(0, Math.round(1180 * Math.exp(-i / 38) + (rng() - 0.5) * 30))
    const tier = i === 0 ? 'CHALLENGER' : lp >= 900 ? 'CHALLENGER' : lp >= 500 ? 'GRANDMASTER' : lp >= 60 ? 'MASTER' : 'DIAMOND'

    // 1-3 mains drawn deterministically from the champion seeds.
    const mainCount = 1 + Math.floor(rng() * 3)
    const firstSeedIndex = Math.floor(rng() * CHAMPION_SEEDS.length)
    const mains = Array.from({ length: mainCount }, (_, m) =>
      CHAMPION_SEEDS[(firstSeedIndex + m * 11) % CHAMPION_SEEDS.length]!)
    const games = 180 + Math.floor(rng() * 420)
    const winRate = 0.5 + (0.62 - 0.5) * Math.exp(-i / 45) + (rng() - 0.5) * 0.04
    const wins = Math.round(games * winRate)

    const topChampions = mains.map((m, idx) => {
      // A single-main player is a one-trick: that champion clears the 85%
      // OTP bar, so isOtp rides through and the row shows the OTP badge.
      // Multi-main players spread their play rate and never trip the flag.
      const soloMain = mains.length === 1
      const playRate = soloMain
        ? 0.86 + rng() * 0.1
        : [0.44, 0.21, 0.12][idx]! + rng() * 0.08
      return {
        championId: m.id,
        games: Math.round(games * playRate),
        playRate: round3(playRate),
        isOtp: soloMain,
        primaryKeystoneId: m.keystone,
        secondaryStyleId: m.secondaryStyle,
        firstItemId: ARCHETYPES[m.archetype].items[0]!,
      }
    })

    // Truemain score on the signature champion (the top main), with
    // deterministic mastery: bigger pools the higher up the ladder a player
    // sits, so the mocked leaderboard reorders visibly under ?sort=dedication.
    const signature = topChampions[0]!
    const dedication = mockDedication(
      signature.championId,
      signature.playRate,
      signature.isOtp,
      signature.games,
      games,
      Math.round(80_000 + rng() * 2_800_000 * Math.exp(-i / 60)),
      1 + Math.floor(rng() * rng() * 4),
      Math.floor(rng() * 25),
    )

    players.push({
      position: mains[0]!.position,
      nameTag: `${gameName}-${tagLine}`,
      row: {
        rank,
        identity: {
          gameName,
          tagLine,
          platformId: REGIONS[region].platforms[0]!,
          profileIconId: 4000 + Math.floor(rng() * 1500),
          summonerLevel: 250 + Math.floor(rng() * 600),
        },
        region,
        ranked: { tier, division: 'I', leaguePoints: lp, score: 10_000 - rank },
        stats: {
          games,
          wins,
          losses: games - wins,
          winRate: round3(winRate),
          kda: round3(1.9 + rng() * 3.4),
        },
        topChampions,
        dedication,
        // Primary is the top main's lane; secondary is the first differing lane
        // among the other mains (null when every main shares one lane), matching
        // the backend's primary/secondary derivation from position share.
        positions: {
          primary: mains[0]!.position,
          secondary: mains.slice(1).map(m => m.position).find(p => p !== mains[0]!.position) ?? null,
        },
        persona: null,
      },
    })
  }
  // Known players (#2016): Sheiden plays a smurf further down the ladder, and a
  // second person owns one account — enough to see a persona name on the
  // leaderboard and a page that lists several accounts.
  for (const [index, persona] of MOCK_PERSONA_ACCOUNTS) players[index]!.row.persona = persona
  return players
}

// A picture from an allowed host that names nobody: the fixtures stay deterministic.
const MOCK_PERSONA_PICTURE = 'https://ddragon.leagueoflegends.com/cdn/14.1.1/img/profileicon/588.png'

export const MOCK_PERSONAS = {
  sheiden: { slug: 'sheiden', displayName: 'Sheiden TV', pictureUrl: MOCK_PERSONA_PICTURE },
  koralis: { slug: 'koralis', displayName: 'Koralis', pictureUrl: null },
} as const

const MOCK_PERSONA_ACCOUNTS: ReadonlyArray<readonly [number, PersonaTagReadModel]> = [
  [0, MOCK_PERSONAS.sheiden],
  [17, MOCK_PERSONAS.sheiden],
  [4, MOCK_PERSONAS.koralis],
]

// Known players whose name contains the term, with their best account's face
// and rank — the mock's take on the backend's PersonaSearch (#2018).
function mockPersonaSearch(needle: string): SearchPlayerReadModel[] {
  return Object.values(MOCK_PERSONAS)
    .filter(persona => persona.displayName.toLowerCase().includes(needle) || persona.slug.includes(needle))
    .map((persona) => {
      const page = mockPersona(persona.slug)!
      const best = page.accounts[0]
      return {
        persona,
        accountCount: page.accounts.length,
        pictureUrl: page.pictureUrl,
        profileIconId: best?.profileIconId ?? null,
        ranked: best?.ranked ? { tier: best.ranked.tier, division: best.ranked.division, leaguePoints: best.ranked.leaguePoints } : null,
      }
    })
}

// A known player an operator merged into another (#2253): the API answers the kept
// one, whose slug sends the page there.
const MOCK_MERGED_PERSONAS: Readonly<Record<string, string>> = { 'sheiden-tv': 'sheiden' }

export function mockPersona(requested: string): PersonaReadModel | null {
  const slug = MOCK_MERGED_PERSONAS[requested] ?? requested
  const owned = players().filter(p => p.row.persona?.slug === slug)
  const persona = owned[0]?.row.persona
  if (!persona) return null
  // The page lists tracked accounts only, the one played most recently first:
  // the mock spaces their last games a day, then a month apart.
  const accounts: PersonaAccountReadModel[] = owned.map(({ row }, index) => ({
    gameName: row.identity.gameName,
    tagLine: row.identity.tagLine ?? '',
    platformId: row.identity.platformId,
    region: row.region,
    profileIconId: row.identity.profileIconId,
    lastPlayedAtUtc: new Date(Date.now() - (index === 0 ? 1 : 32) * 86_400_000).toISOString(),
    ranked: row.ranked && {
      tier: row.ranked.tier,
      division: row.ranked.division,
      leaguePoints: row.ranked.leaguePoints,
      wins: row.stats.wins,
      losses: row.stats.losses,
    },
    topChampions: row.topChampions.map(c => ({ championId: c.championId, games: c.games, playRate: c.playRate, isOtp: c.isOtp })),
  }))
  return {
    slug: persona.slug,
    displayName: persona.displayName,
    pictureUrl: persona.pictureUrl,
    links: slug === 'sheiden'
      ? [
          { kind: 'twitch', url: 'https://www.twitch.tv/sheiden' },
          { kind: 'youtube', url: 'https://www.youtube.com/@sheiden' },
          { kind: 'x', url: 'https://x.com/sheiden' },
          { kind: 'leaguepedia', url: 'https://lol.fandom.com/wiki/Sheiden' },
        ]
      : [],
    accounts,
  }
}

let playersCache: MockPlayer[] | null = null
export function players(): MockPlayer[] {
  playersCache ??= buildPlayers()
  return playersCache
}

/** Parse + clamp 1-indexed pagination params, mirroring the backend's clamping. */
export function pageParams(
  query: Record<string, unknown>,
  fallbackSize: number,
  maxSize: number,
): { page: number, pageSize: number } {
  const page = Math.max(1, Number.parseInt(String(query.page ?? '1'), 10) || 1)
  // Absent/unparseable pageSize falls back to the default; any parsed number
  // (including an explicit 0) clamps into [1, maxSize] — so pageSize=0 lands on
  // 1 like every other out-of-range value rather than silently reverting to
  // the default.
  const parsedSize = Number.parseInt(String(query.pageSize ?? ''), 10)
  const pageSize = Math.min(maxSize, Math.max(1, Number.isNaN(parsedSize) ? fallbackSize : parsedSize))
  return { page, pageSize }
}

export function mockLeaderboard(query: Record<string, unknown>): LeaderboardResponse {
  // Capped at 50, the backend's `[Range(1, 50)]`.
  const { page, pageSize } = pageParams(query, 25, 50)
  const region = typeof query.region === 'string' ? query.region : null
  const position = typeof query.position === 'string' ? query.position : null
  const championId = Number.parseInt(String(query.championId ?? ''), 10) || null
  const otpOnly = query.otpOnly === 'true' || query.otpOnly === true || query.otpOnly === '1'

  let rows = players()
  if (region) rows = rows.filter(p => p.row.region === region)
  if (position) rows = rows.filter(p => p.position === position)
  if (championId) rows = rows.filter(p => p.row.topChampions.some(c => c.championId === championId))
  // otpOnly narrows to one-tricks; with a champion filter it means "OTP of that
  // champion", mirroring the backend's single-row predicate.
  if (otpOnly) {
    rows = championId
      ? rows.filter(p => p.row.topChampions.some(c => c.championId === championId && c.isOtp))
      : rows.filter(p => p.row.topChampions.some(c => c.isOtp))
  }

  // `?sort=dedication|games|kda|winRate` re-ranks on that figure, as the
  // backend does (desc, a missing figure last, then the ladder order as the
  // tiebreak — `sort` is stable). Anything else keeps the seeded ladder order,
  // which already stands in for the ranked-standing sort.
  const sort = parseLeaderboardSort(query.sort)
  if (sort !== 'rank') {
    const figure = (p: typeof rows[number]): number | null => {
      switch (sort) {
        case 'dedication': return p.row.dedication?.score ?? null
        case 'games': return p.row.stats.games || null
        case 'kda': return p.row.stats.kda
        case 'winRate': return p.row.stats.winRate
      }
    }
    rows = [...rows].sort((a, b) => (figure(b) ?? -1) - (figure(a) ?? -1))
  }

  const start = (page - 1) * pageSize
  return {
    // Re-rank within the filtered set, as the backend does.
    rows: rows.slice(start, start + pageSize).map((p, i) => ({ ...p.row, rank: start + i + 1 })),
    page,
    pageSize,
    total: rows.length,
  }
}

export function mockSearch(q: string): SearchResponse {
  const needle = q.trim().toLowerCase()
  if (needle.length < 2) return { results: [], players: [] }
  return {
    players: needle.includes('#') ? [] : mockPersonaSearch(needle),
    results: players()
      .filter(p => p.row.identity.gameName.toLowerCase().includes(needle))
      .slice(0, 8)
      .map(p => ({
        identity: p.row.identity,
        region: p.row.region,
        ranked: p.row.ranked
          ? { tier: p.row.ranked.tier, division: p.row.ranked.division, leaguePoints: p.row.ranked.leaguePoints }
          : null,
        topChampionIds: p.row.topChampions.map(c => c.championId),
        positions: p.row.positions,
      })),
  }
}

export function findPlayer(nameTag: string): MockPlayer | undefined {
  const target = nameTag.toLowerCase()
  return players().find(p => p.nameTag.toLowerCase() === target)
}

export function mockProfile(player: MockPlayer): ProfileReadModel {
  const { row } = player
  const stats = row.stats
  return {
    identity: row.identity,
    ranked: row.ranked && {
      tier: row.ranked.tier,
      division: row.ranked.division,
      leaguePoints: row.ranked.leaguePoints,
      wins: stats.wins,
      losses: stats.losses,
      winRate: stats.winRate,
    },
    mains: row.topChampions.map((c, index, all) => ({
      championId: c.championId,
      games: c.games,
      // The window the count is a share of, derived from the same play rate the
      // row already carries, so the mock's qualifier can't drift from its count.
      sampleMatches: c.playRate > 0 ? Math.round(c.games / c.playRate) : c.games,
      playRate: c.playRate,
      primaryPosition: seedsById.get(c.championId)?.position ?? '',
      isOtp: c.isOtp,
      // An account with three mains or more keeps its last one aged out of
      // retention, so the retired-sample state (#1216) is reachable (Noxsmith-1441).
      isSampleRetired: all.length >= 3 && index === all.length - 1,
      measuredAtUtc: new Date(Date.now() - (all.length >= 3 && index === all.length - 1 ? 40 * DAY_MS : 0)).toISOString(),
    })),
    // Same payload the leaderboard row carries, so the profile card and the
    // leaderboard column agree — exactly as they do against the real backend.
    dedication: row.dedication,
    persona: row.persona,
    positions: [
      { position: player.position, games: Math.round(stats.games * 0.78), rate: 0.78 },
      { position: player.position === 'MIDDLE' ? 'TOP' : 'MIDDLE', games: Math.round(stats.games * 0.15), rate: 0.15 },
      { position: player.position === 'BOTTOM' ? 'UTILITY' : 'BOTTOM', games: Math.round(stats.games * 0.07), rate: 0.07 },
    ],
  }
}

/**
 * The ranked card's Grandmaster / Challenger lines (#2174): the same flat 500 / 900 LP
 * the mock histories are labelled with (`apexTierForLp`), one entry per day of the window,
 * so a mock apex curve changes colour where it crosses them.
 */
export function mockApexCutoffs(query: Record<string, unknown>): ApexCutoffsReadModel {
  const days = Math.min(Math.max(Number(query.days) || 90, 1), 730)
  const now = Date.now()
  const entries = Array.from({ length: days }, (_, i) => ({
    dateUtc: new Date(now - (days - 1 - i) * DAY_MS).toISOString().slice(0, 10),
    grandmasterMinLp: 500,
    challengerMinLp: 900,
  }))
  return { entries }
}

/** The fixture's flat Grandmaster / Challenger lines, in LP above the Master floor. */
function apexTierForLp(lp: number): { tier: string, division: string } {
  if (lp >= 900) return { tier: 'CHALLENGER', division: 'I' }
  if (lp >= 500) return { tier: 'GRANDMASTER', division: 'I' }
  return { tier: 'MASTER', division: 'I' }
}

export function mockRankHistory(player: MockPlayer): RankHistoryReadModel {
  const endLp = player.row.ranked?.leaguePoints ?? 0
  const apex = player.row.ranked?.tier !== 'DIAMOND'
  const rng = mulberry32(player.row.rank * 733)
  const now = Date.now()
  const days = 60
  const entries = Array.from({ length: days }, (_, i) => {
    const day = days - 1 - i
    const progress = 1 - day / (days - 1)
    const eased = progress * progress * (3 - 2 * progress)
    const startLp = apex ? Math.max(0, endLp - 320) : 20
    const lp = Math.max(0, Math.round(startLp + (endLp - startLp) * eased + Math.sin(day / 4.1) * 14 + (rng() - 0.5) * 8))
    const tier = apex ? apexTierForLp(lp).tier : 'DIAMOND'
    return {
      capturedAtUtc: new Date(now - day * DAY_MS).toISOString(),
      tier,
      division: 'I',
      leaguePoints: !apex ? Math.min(99, lp) : lp,
    }
  })
  return { entries }
}

/**
 * Activity grid (#927, reshaped in #1473, month window in #1483). One unit — the
 * UTC day — over four windows, the same shape the endpoint serves: the month is
 * the last thirty days, the patch window opens on the patch's first day (measured
 * server-side over everyone's matches, so it starts before this player's own
 * first game of it), the week window is the last seven days, and the day window
 * is whatever was played today.
 */
export function mockActivity(player: MockPlayer): TruemainActivityReadModel {
  const rng = mulberry32(player.row.rank * 4409)
  const now = Date.now()
  // The patch is a fortnight old and the player only joined it on its fourth
  // day, so the grid opens on a run of idle tiles — the case the measured window
  // exists to draw, and the one a per-player bound would silently hide.
  const patchDays = 13
  const firstPlayedDay = 24
  const winRate = player.row.stats.winRate ?? 0.5

  interface Game { startUtc: number, win: boolean, championId: number }
  const games: Game[] = []
  const pool = player.row.topChampions.map(champion => champion.championId)
  for (let day = firstPlayedDay; day >= 0; day--) {
    // A rest day every so often, so the grid carries genuinely empty cells next
    // to the played ones. Never today, or the day window opens on its empty state;
    // always on days 11-13, so the patch window opens on a run of idle tiles.
    const quiet = day >= 11 && day <= 13
    const perDay = quiet || (day > 0 && rng() < 0.22) ? 0 : 1 + Math.floor(rng() * 4)
    for (let i = 0; i < perDay; i++) {
      games.push({
        startUtc: now - day * DAY_MS + i * 40 * 60 * 1000,
        win: rng() < winRate,
        championId: pool[Math.floor(rng() * pool.length)] ?? pool[0] ?? 157,
      })
    }
  }

  const isoDay = (ms: number) => new Date(ms).toISOString().slice(0, 10)
  const floorDay = (ms: number) => Date.parse(`${isoDay(ms)}T00:00:00.000Z`)

  function byDay(firstDay: number, lastDay: number): TruemainActivityBucketReadModel[] {
    const totals = new Map<number, { games: number, wins: number }>()
    for (const game of games) {
      const slot = floorDay(game.startUtc)
      const current = totals.get(slot) ?? { games: 0, wins: 0 }
      totals.set(slot, { games: current.games + 1, wins: current.wins + (game.win ? 1 : 0) })
    }

    const buckets: TruemainActivityBucketReadModel[] = []
    for (let slot = firstDay; slot <= lastDay; slot += DAY_MS) {
      const hit = totals.get(slot)
      buckets.push({
        key: isoDay(slot),
        startUtc: new Date(slot).toISOString(),
        games: hit?.games ?? 0,
        wins: hit?.wins ?? 0,
        // Null, never 0, on an untouched day — the whole point of the grid.
        winRate: hit ? hit.wins / hit.games : null,
        championId: null,
      })
    }
    return buckets
  }

  function series(
    mode: ActivityMode,
    patch: string | null,
    buckets: TruemainActivityBucketReadModel[],
  ): TruemainActivitySeriesReadModel {
    const total = buckets.reduce((sum, bucket) => sum + bucket.games, 0)
    const wins = buckets.reduce((sum, bucket) => sum + bucket.wins, 0)
    return {
      mode,
      patch,
      coverageFromUtc: buckets[0]?.startUtc ?? null,
      coverageToUtc: buckets[buckets.length - 1]?.startUtc ?? null,
      buckets,
      games: total,
      wins,
      winRate: total === 0 ? null : wins / total,
    }
  }

  const today = floorDay(now)
  const dayBuckets: TruemainActivityBucketReadModel[] = games
    .filter(game => floorDay(game.startUtc) === today)
    .map(game => ({
      key: `MOCK_${game.startUtc}`,
      startUtc: new Date(game.startUtc).toISOString(),
      games: 1,
      wins: game.win ? 1 : 0,
      winRate: game.win ? 1 : 0,
      championId: game.championId,
    }))

  return {
    month: series('month', null, byDay(today - 29 * DAY_MS, today)),
    patch: series('patch', '15.14', byDay(today - patchDays * DAY_MS, today)),
    week: series('week', null, byDay(today - 6 * DAY_MS, today)),
    day: series('day', null, dayBuckets),
  }
}
