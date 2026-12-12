// Dev API mock — Composition build (builder page) and the games it was computed from.
// Mounted through `server/dev/api-mock.ts`; see its header.

import type { CompositionBuildGamesResponse, CompositionBuildResponse, CompositionGameReadModel, MatchSummaryReadModel } from '#shared/contract/api'
import { POSITIONS } from '#shared/utils/positions'
import { runePage } from './champions'
import { PLAYER_COUNT, pageParams, players } from './players'
import { ARCHETYPES, CHAMPION_SEEDS, latestShortPatch, mulberry32, round3, seed, seedsById } from './seeds'

// ─── Composition build (builder page) ────────────────────────────────────────
// Deterministic per champion; the POST body is deliberately ignored — the
// builder page only needs a realistic payload to render, and a body-sensitive
// mock would just re-implement the backend scorer.

export async function mockCompositionBuild(id: number, body?: unknown): Promise<CompositionBuildResponse> {
  // Unseeded champions still get a plausible payload (fighter defaults): the
  // builder lets you pick any champion, unlike the seeded directory pages.
  const s = seedsById.get(id) ?? seed(id, 'MIDDLE', 'fighter', 8010, 8000, 8400, 0.508, 0.04)
  const patch = await latestShortPatch()
  const rng = mulberry32(s.id * 131 + 7)
  const archetype = ARCHETYPES[s.archetype]

  // Mirror the backend's matchup requirement from the request body: the role
  // opponent is the enemy slot at the player's own position. A deterministic
  // sliver of opponents (id % 23 === 0, e.g. Kayn 141… pick around to find
  // one) reads as "never recorded" so the fallback path can be eyeballed.
  const draft = (body ?? {}) as {
    position?: string
    allies?: Array<{ championId?: number, position?: string }>
    enemies?: Array<{ championId?: number, position?: string }>
  }
  const position = typeof draft.position === 'string' ? draft.position.toUpperCase() : s.position
  const roleOpponent = (draft.enemies ?? []).find(slot =>
    typeof slot.position === 'string' && slot.position.toUpperCase() === position)
  const matchupRequested = roleOpponent?.championId !== undefined
  const matchupFound = !matchupRequested || (roleOpponent!.championId! % 23 !== 0)
  const slotCount = (draft.allies?.length ?? 0) + (draft.enemies?.length ?? 0)

  // Fewer games as the draft gets more constrained, so the thin-data state is
  // reachable in mock mode (the real API returns the true selected count).
  // A second deterministic sliver of opponents (id % 17 === 0, e.g. Teemo)
  // comes back as a barely-recorded matchup, so the matchup page's thin-sample
  // fallback (#921) is reachable without filling all eight draft slots.
  const thinMatchup = matchupRequested && matchupFound && roleOpponent!.championId! % 17 === 0
  const games = thinMatchup ? 3 : Math.max(6, Math.round(100 - slotCount * 11))
  const wins = Math.round(games * Math.min(0.6, s.wr + rng() * 0.02))
  const set = (itemIds: number[], shareOf: number) => ({
    itemIds,
    games: Math.max(1, Math.min(games, Math.round(games * shareOf))),
    pickRate: round3(shareOf),
    winRate: round3(Math.min(0.62, Math.max(0.42, s.wr + (rng() - 0.5) * 0.08))),
  })

  if (!matchupFound) {
    return {
      championId: s.id,
      position,
      patch,
      eloBracket: 'all',
      matchupRequested,
      matchupFound,
      confidence: {
        sampleSize: 0,
        candidatePoolSize: 2400 + Math.round(rng() * 2000),
        truemainGameCount: 0,
        maxPossibleScore: 10 + slotCount * 3,
        meanSimilarity: 0,
      },
      // Nothing sampled, so nothing to judge: the strip must show em dashes here,
      // never a 0% lane.
      lane: {
        measuredGames: 0,
        decidedGames: 0,
        winRate: null,
        averageGoldDiffAt15: null,
        averageXpDiffAt15: null,
      },
      build: {
        gamesConsidered: 0,
        wins: 0,
        runePage: null,
        starterItems: null,
        boots: null,
        corePath: null,
        summonerSpells: null,
        skillOrder: null,
        firstItemId: 0,
        buildTree: [],
      },
    }
  }

  const treeItems = archetype.items
  const treeChild = (index: number, share: number) => ({
    itemId: treeItems[index]!,
    games: Math.round(games * share),
    wins: Math.round(games * share * s.wr),
    pickRate: round3(share),
    children: treeItems[index + 2] === undefined
      ? []
      : [{
          itemId: treeItems[index + 2]!,
          games: Math.round(games * share * 0.4),
          wins: Math.round(games * share * 0.4 * s.wr),
          pickRate: round3(0.4),
          children: [],
        }],
  })

  return {
    championId: s.id,
    position,
    patch,
    eloBracket: 'all',
    matchupRequested,
    matchupFound,
    confidence: {
      sampleSize: games,
      candidatePoolSize: 2400 + Math.round(rng() * 2000),
      truemainGameCount: Math.round(games * (0.6 + rng() * 0.35)),
      maxPossibleScore: 10 + slotCount * 3,
      // More filled slots read as a tighter (lower) mean similarity, so the
      // confidence strip visibly reacts to draft edits in mock mode.
      meanSimilarity: round3(Math.max(0.18, 0.75 - slotCount * 0.05 + rng() * 0.1)),
    },
    // Judged over the sampled games (#1117): fewer are measurable than sampled (a
    // game that ended before 15 min is not a judgeable lane), fewer still decided,
    // and the XP gap points the other way one champion in three so the "gold ahead,
    // XP behind" reading is reachable without a backend.
    lane: (() => {
      const measured = Math.max(1, Math.round(games * (0.7 + rng() * 0.25)))
      const decided = Math.max(0, Math.round(measured * (0.45 + rng() * 0.3)))
      const gold = Math.round((s.wr - 0.5) * 4200 + (rng() - 0.5) * 400)
      return {
        measuredGames: measured,
        decidedGames: decided,
        winRate: decided === 0 ? null : round3(Math.min(0.85, Math.max(0.15, s.wr + (rng() - 0.5) * 0.2))),
        averageGoldDiffAt15: gold,
        averageXpDiffAt15: Math.round(gold * (s.id % 3 === 0 ? -0.4 : 0.55) + (rng() - 0.5) * 260),
      }
    })(),
    build: {
      gamesConsidered: games,
      wins,
      runePage: runePage(s, s.keystone, Math.round(games * 0.46), 0.46, s.wr + 0.008, rng),
      starterItems: set(archetype.starterItems, 0.6 + rng() * 0.1),
      boots: set([archetype.boots[0]!], 0.55 + rng() * 0.1),
      corePath: set(archetype.items.slice(0, 3), 0.38 + rng() * 0.1),
      summonerSpells: {
        spell1Id: archetype.spells[0],
        spell2Id: archetype.spells[1],
        games: Math.round(games * 0.9),
        pickRate: 0.9,
        winRate: round3(s.wr),
      },
      skillOrder: {
        sequence: [...archetype.skillOrders[0]!],
        games: Math.round(games * 0.72),
        pickRate: 0.72,
        winRate: round3(s.wr + 0.004),
      },
      firstItemId: treeItems[0]!,
      buildTree: [treeChild(1, 0.55), treeChild(2, 0.3)].filter(node => node.itemId !== undefined),
    },
  }
}

/**
 * Games the composition recommendation was computed from (#940), paged. Mirrors
 * `mockCompositionBuild`'s matchup/games-count logic exactly (same seed, same
 * draft-derived `games`) so a drawer opened right after a recommendation loads
 * always lists a sample consistent with the confidence strip that opened it.
 * Games at even indices are attributed to mains (roughly matching the
 * `truemainGameCount` share the recommendation reports) and lead the page, per
 * the real selection's mains-first order.
 */
export async function mockCompositionBuildGames(id: number, body: unknown, query: Record<string, unknown>): Promise<CompositionBuildGamesResponse> {
  const s = seedsById.get(id) ?? seed(id, 'MIDDLE', 'fighter', 8010, 8000, 8400, 0.508, 0.04)
  const patch = await latestShortPatch()
  const rng = mulberry32(s.id * 131 + 7)
  const archetype = ARCHETYPES[s.archetype]

  const draft = (body ?? {}) as {
    position?: string
    allies?: Array<{ championId?: number, position?: string }>
    enemies?: Array<{ championId?: number, position?: string }>
  }
  const position = typeof draft.position === 'string' ? draft.position.toUpperCase() : s.position
  const roleOpponent = (draft.enemies ?? []).find(slot =>
    typeof slot.position === 'string' && slot.position.toUpperCase() === position)
  const matchupRequested = roleOpponent?.championId !== undefined
  const matchupFound = !matchupRequested || (roleOpponent!.championId! % 23 !== 0)
  const slotCount = (draft.allies?.length ?? 0) + (draft.enemies?.length ?? 0)
  const thinMatchup = matchupRequested && matchupFound && roleOpponent!.championId! % 17 === 0
  const total = matchupFound ? (thinMatchup ? 3 : Math.max(6, Math.round(100 - slotCount * 11))) : 0
  const maxPossibleScore = 10 + slotCount * 3

  const { page, pageSize } = pageParams(query, 10, 25)
  const start = (page - 1) * pageSize
  const count = Math.max(0, Math.min(pageSize, total - start))
  const now = Date.now()

  const games: CompositionGameReadModel[] = Array.from({ length: count }, (_, i): CompositionGameReadModel => {
    const index = start + i
    const gameRng = mulberry32(s.id * 733 + index * 197)
    const isTruemain = index % 2 === 0
    const win = gameRng() < Math.min(0.6, s.wr + gameRng() * 0.02)
    const duration = 1350 + Math.floor(gameRng() * 1100)
    const perf = 28 + Math.floor(gameRng() * 62)
    const placement = 1 + Math.floor((100 - perf) / 100 * 10)
    const topOfTeam = placement <= 3
    const selfTeam = gameRng() < 0.5 ? 100 : 200
    const pilotIndex = (s.id * 7 + index * 11) % PLAYER_COUNT
    const pilot = players()[pilotIndex]!
    const pool = CHAMPION_SEEDS

    const participants = Array.from({ length: 10 }, (_, slot) => {
      let otherIndex = (pilotIndex + slot * 17 + index) % PLAYER_COUNT
      if (otherIndex === pilotIndex) otherIndex = (otherIndex + 1) % PLAYER_COUNT
      const other = players()[otherIndex]!
      return {
        championId: slot === 0 ? s.id : pool[(index * 7 + slot * 13) % pool.length]!.id,
        teamId: slot < 5 ? selfTeam : selfTeam === 100 ? 200 : 100,
        position: POSITIONS[slot % 5]!,
        gameName: slot === 0 ? pilot.row.identity.gameName : other.row.identity.gameName,
        tagLine: slot === 0 ? pilot.row.identity.tagLine : other.row.identity.tagLine,
      }
    })

    const match: MatchSummaryReadModel = {
      matchId: `EUW1_COMPG_${s.id}_${index}`,
      isTruncated: false,
      queueId: 420,
      gameMode: 'CLASSIC',
      gameStartTimeUtc: new Date(now - (index * 13 + 5) * 60 * 60 * 1000).toISOString(),
      gameDurationSeconds: duration,
      self: {
        championId: s.id,
        championLevel: 12 + Math.floor(gameRng() * 7),
        summoner1Id: archetype.spells[0],
        summoner2Id: archetype.spells[1],
        primaryStyleId: s.primaryStyle,
        subStyleId: s.secondaryStyle,
        keystoneId: s.keystone,
        kills: Math.floor(gameRng() * 12),
        deaths: Math.floor(gameRng() * 8),
        assists: Math.floor(gameRng() * 14),
        cs: Math.round(duration / 60 * (5.5 + gameRng() * 3.5)),
        killParticipation: round3(Math.min(0.9, 0.3 + gameRng() * 0.5)),
        items: [...archetype.items.slice(0, 5), archetype.boots[0]!],
        trinketItemId: 3364,
        roleBoundItemId: 0,
        teamId: selfTeam,
        position,
        win,
        lpDelta: win ? 14 + Math.floor(gameRng() * 12) : -(12 + Math.floor(gameRng() * 12)),
        performanceScore: perf,
        placement,
        isMvp: win && topOfTeam,
        isAce: !win && topOfTeam,
      },
      participants,
    }

    return {
      // Similarity descends within the page, mains-first ties broken the same
      // way the real selection breaks them: index order.
      score: Math.max(0, maxPossibleScore - index),
      isTruemain,
      pilot: {
        gameName: pilot.row.identity.gameName,
        tagLine: pilot.row.identity.tagLine,
        profileIconId: pilot.row.identity.profileIconId,
      },
      match,
    }
  })

  return {
    championId: s.id,
    position,
    patch,
    page,
    pageSize,
    total,
    truncatedGames: 12,
    maxPossibleScore,
    games,
  }
}
