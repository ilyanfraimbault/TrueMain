import { formatCount } from '#shared/utils/counts'
import { formatPercentage } from '#shared/utils/percentages'
import { formatRank } from '#shared/utils/ranks'

// Row count of the homepage truemains teaser, shared by the page's fetch and
// the panel's skeleton. Seven two-line player rows stand as tall as the tier
// list teaser's eight single-line rows, so the two cards end level.
export const TRUEMAINS_TEASER_ROWS = 7

// The homepage teasers' rows are links whose column heads are drawn once,
// above them, and hidden from assistive tech, so each row link carries its
// whole line as one sentence with the column names (#2729), the way
// `ChampionTierChip` names its link. Without it a screen reader read
// "1Lee SinS52%6%", and the rank behind a hover-only tooltip not at all.

export interface TierlistTeaserRow {
  place: number
  name: string
  lane: string | null | undefined
  tier: string
  winRate: number
  pickRate: number
}

/** "1. Lee Sin, Jungle, tier S, win rate 52%, pick rate 6%". */
export function tierlistTeaserRowLabel(row: TierlistTeaserRow): string {
  return [
    `${row.place}. ${row.name}`,
    row.lane,
    `tier ${row.tier}`,
    `win rate ${formatPercentage(row.winRate)}`,
    `pick rate ${formatPercentage(row.pickRate)}`,
  ].filter(Boolean).join(', ')
}

export interface TruemainsTeaserRow {
  place: number
  riotId: string
  main: string | null
  ranked: { tier: string, division: string, leaguePoints: number } | null
  wins: number | null
  losses: number | null
  winRate: number | null
}

/** "1. Name#TAG, main Ahri, Challenger · 1,204 LP, 120 wins 98 losses, win rate 55%". */
export function truemainsTeaserRowLabel(row: TruemainsTeaserRow): string {
  return [
    `${row.place}. ${row.riotId}`,
    row.main ? `main ${row.main}` : null,
    row.ranked ? formatRank(row.ranked.tier, row.ranked.division, { lp: row.ranked.leaguePoints }) : 'unranked',
    row.wins !== null && row.losses !== null ? `${formatCount(row.wins)} wins ${formatCount(row.losses)} losses` : null,
    row.winRate === null ? null : `win rate ${formatPercentage(row.winRate, 0)}`,
  ].filter(Boolean).join(', ')
}
