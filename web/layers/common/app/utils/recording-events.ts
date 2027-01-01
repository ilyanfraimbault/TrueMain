import type { Moment, MomentCast, MomentDuel, MomentSide } from '#common/utils/recording-moments'
import type { RecapTurningPoint } from '#common/utils/recording-curve'
import { momentDuel, momentLabel, momentSide } from '#common/utils/recording-moments'

/**
 * What the recap's timeline draws as dots, on two rows: the player's own events
 * above the track, the rest of the game's on it. Pure, so the components only
 * place and paint them.
 */

/**
 * One event: a moment of the recording, a turning point of the win-probability
 * curve, or both when they are the same event. `moment` is null for a turning
 * point the recording keeps no moment of — a kill between other players.
 */
export interface TimelineEvent {
  videoMs: number
  side: MomentSide
  moment: Moment | null
  swing: RecapTurningPoint | null
}

export interface TimelineRows {
  /** The player's kills, deaths, assists and marks. */
  own: TimelineEvent[]
  /** The objectives, and the turning points the player had no part in. */
  game: TimelineEvent[]
}

/** The shell and the curve place the same instant through the same anchor; this only absorbs rounding. */
const SAME_INSTANT_MS = 500

const isOwn = ({ kind }: Moment) => kind === 'kill' || kind === 'death' || kind === 'assist' || kind === 'marked'

/** Whether a turning point is the event a moment already tells. */
function isSameEvent(point: RecapTurningPoint, moment: Moment): boolean {
  if (moment.kind === 'marked') return false
  if (point.videoMs < moment.videoMs - SAME_INSTANT_MS || point.videoMs > moment.endVideoMs + SAME_INSTANT_MS) return false
  if (!isOwn(moment)) return point.icon === moment.kind && point.ours === moment.ally
  if (point.icon !== 'kill' || point.ours !== (moment.kind !== 'death')) return false
  // Moments kept by an older build name nobody: the instant and the side decide alone.
  if (moment.kind === 'death') return moment.killerId === null || moment.killerId === point.killerId
  return !moment.victimIds.length || (point.victimId !== null && moment.victimIds.includes(point.victimId))
}

/** The recording's moments and the curve's turning points as the timeline's two rows, each event once. */
export function timelineRows(moments: Moment[], turningPoints: RecapTurningPoint[]): TimelineRows {
  const left = new Set(turningPoints)
  const events = moments.map((moment): TimelineEvent => {
    const same = [...left].filter(point => isSameEvent(point, moment))
    for (const point of same) left.delete(point)
    // One kill's change is not the whole multi-kill's: that one carries none.
    return { videoMs: moment.videoMs, side: momentSide(moment), moment, swing: moment.kills > 1 ? null : same[0] ?? null }
  })
  const others = [...left].map((point): TimelineEvent => ({
    videoMs: point.videoMs,
    side: point.ours ? 'ally' : 'enemy',
    moment: null,
    swing: point,
  }))
  return {
    own: events.filter(event => event.moment && isOwn(event.moment)),
    game: [...events.filter(event => event.moment && !isOwn(event.moment)), ...others].sort((a, b) => a.videoMs - b.videoMs),
  }
}

export function eventLabel(event: TimelineEvent): string {
  return event.moment ? momentLabel(event.moment) : event.swing?.label ?? ''
}

/** Who killed whom, in champions; null for an objective and when nobody can be named. */
export function eventDuel(event: TimelineEvent, cast: MomentCast): MomentDuel | null {
  if (event.moment) return momentDuel(event.moment, cast)
  const champion = (participant: number | null | undefined) => (participant ? cast.champions.get(participant) ?? null : null)
  const killer = champion(event.swing?.killerId)
  const victim = champion(event.swing?.victimId)
  return killer === null && victim === null ? null : { killer, victims: victim === null ? [] : [victim] }
}
