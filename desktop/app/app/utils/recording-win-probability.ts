import type { WinProbabilitySwingKind } from '#shared/types/win-probability'
import type { MomentKind, RecordingWinProbability } from '~/types/recordings'
import { buildWinProbability } from '#common/utils/win-probability-timeline'
import { describeSwing, forTeam, SWINGS_SHOWN } from '#common/utils/win-probability-swing'
import type { RecapWinProbability } from '#common/utils/recording-curve'

/**
 * A recorded game's win-probability curve and turning points, placed
 * on its video: the shared model (`buildWinProbability`) run on the timeline
 * the recording kept, read for the player's side, every game time moved onto
 * the video the way the shell places the moments.
 */

const ICONS: Record<WinProbabilitySwingKind, MomentKind> = {
  kill: 'kill',
  turret: 'tower',
  inhibitor: 'inhibitor',
  dragon: 'dragon',
  elder: 'elder',
  baron: 'baron',
}

/**
 * The video time of a moment of the game: the shell's `Anchor::video_ms` —
 * the last segment starting at or before it (the first one before any), its
 * offset added, never before the video's start — then clamped to the video's
 * length as `moments::on_video` clamps the moments. Change one, change both.
 */
export function videoMsAt(clock: RecordingWinProbability['clock'], gameMs: number, durationMs: number | null): number {
  const segment = [...clock].reverse().find(entry => entry.fromGameMs <= gameMs) ?? clock[0]
  const video = Math.max(gameMs + (segment?.offsetMs ?? 0), 0)
  return durationMs === null ? video : Math.min(video, durationMs)
}

/** The curve and turning points on the video; null when the game gets no curve. */
export function recapWinProbability(
  data: RecordingWinProbability,
  championName: (championId: number) => string,
): RecapWinProbability | null {
  if (!data.clock.length) return null
  const built = buildWinProbability(data.timeline)
  if (!built) return null
  const place = (gameMs: number) => videoMsAt(data.clock, gameMs, data.durationMs)
  const champions = new Map(data.champions.map(entry => [entry.participantId, entry.championId]))
  const context = {
    perspectiveTeamId: data.teamId,
    championName: (participantId: number) => {
      const championId = champions.get(participantId)
      return championId ? championName(championId) : 'Unknown'
    },
  }
  return {
    curve: built.points.map(point => ({ videoMs: place(point.ms), p: forTeam(point.p, data.teamId, 'probability') })),
    turningPoints: built.swings.slice(0, SWINGS_SHOWN).map(swing => ({
      ...describeSwing(swing, context),
      gameMs: swing.ms,
      videoMs: place(swing.ms),
      icon: ICONS[swing.kind],
      killerId: swing.kind === 'kill' ? swing.killerId : null,
      victimId: swing.kind === 'kill' ? swing.victimId : null,
    })),
  }
}
