import type { LaningForm, PlayerForm } from '~/types/loading'
import { readValue } from '~/types/loading'
import type { BoardSeat } from '~/utils/game-board'
import { championRecord } from '~/utils/player-intel'
import { formatSigned } from '#shared/utils/deltas'
import { formatKdaRatio } from '#shared/utils/kda'
import { formatPercentage } from '#shared/utils/percentages'

/**
 * A lane's two players side by side, for the matchup under the board: how each
 * does on the champion they are on, and the leads they take at fifteen minutes.
 */

export interface MatchupFigure {
  /** As printed; null when there is none to print. */
  text: string | null
  /** The bar beside it, 0..1. */
  fill: number
  /** Behind the other player's figure. */
  behind: boolean
  pending: boolean
}

export interface MatchupLine {
  label: string
  ally: MatchupFigure
  enemy: MatchupFigure
}

export interface MatchupGroup {
  title: string
  lines: MatchupLine[]
}

interface Reading {
  value: number | null
  pending: boolean
}

function line(label: string, ally: Reading, enemy: Reading, full: number, print: (value: number) => string): MatchupLine {
  const figure = (own: Reading, other: Reading): MatchupFigure => ({
    text: own.value === null ? null : print(own.value),
    fill: own.value === null ? 0 : Math.max(0, Math.min(1, own.value / full)),
    behind: own.value !== null && other.value !== null && own.value < other.value,
    pending: own.pending,
  })
  return { label, ally: figure(ally, enemy), enemy: figure(enemy, ally) }
}

/** The bars' full lengths: a figure this high fills its own. */
const FULL = { rate: 1, games: 20, kda: 6, gold: 1000, cs: 15, xp: 800 }

export function matchupGroups(ally: BoardSeat, enemy: BoardSeat): MatchupGroup[] {
  const onChampion = (seat: BoardSeat, read: (form: PlayerForm) => number | null): Reading => {
    if (seat.line?.kind !== 'known') return { value: null, pending: false }
    const form = readValue(seat.line.form)
    return { value: form && read(form), pending: seat.line.form.state === 'pending' }
  }
  const atFifteen = (seat: BoardSeat, read: (laning: LaningForm) => number | null): Reading => {
    if (seat.line?.kind !== 'known') return { value: null, pending: false }
    const laning = readValue(seat.line.laning)
    return { value: laning && read(laning), pending: seat.line.laning.state === 'pending' }
  }
  const champion = (label: string, read: (form: PlayerForm) => number | null, full: number, print: (value: number) => string) =>
    line(label, onChampion(ally, read), onChampion(enemy, read), full, print)
  const lead = (label: string, read: (laning: LaningForm) => number | null, full: number) =>
    line(label, atFifteen(ally, read), atFifteen(enemy, read), full, value => formatSigned(value))

  return [
    {
      title: 'On the champion, last 20 games',
      lines: [
        champion('Win rate', form => championRecord(form)?.winRate ?? null, FULL.rate, value => formatPercentage(value, 0)),
        champion('Games', form => form.championGames, FULL.games, String),
        champion('KDA', form => championRecord(form)?.kda ?? null, FULL.kda, formatKdaRatio),
      ],
    },
    {
      title: 'Average lead at 15 minutes',
      lines: [
        lead('Gold', laning => laning.goldDiff15, FULL.gold),
        lead('CS', laning => laning.csDiff15, FULL.cs),
        lead('XP', laning => laning.xpDiff15, FULL.xp),
      ],
    },
  ]
}

/** What a player's part of the lane's chance rests on: their last games on the champion, or why there are none. */
export function formBasis(seat: BoardSeat, name: string, championName: string): string {
  if (seat.line?.kind !== 'known') return 'Anonymous player'
  const read = seat.line.laning
  if (read.state === 'pending') return `${name}, still reading`
  if (read.state === 'failed') return `${name}, no history`
  const { games, wins } = read.value
  if (games === 0) return `${name}, first time on ${championName}`
  return `${name}, ${wins}W ${games - wins}L on ${championName}`
}
