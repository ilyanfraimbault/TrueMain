import type { DescribedSwing } from '#common/utils/win-probability-swing'
import type { MomentKind } from '#common/utils/recording-moments'

/**
 * A recorded game's win-probability curve and turning points as the recap's
 * timeline draws them, on the video's clock. The app places the game's curve on
 * its video (`desktop/app/app/utils/recording-win-probability.ts`); `/download`
 * draws a sample.
 */

/** A point of the curve on the video: the player's side's chance, 0..1. */
export interface RecapCurvePoint {
  videoMs: number
  p: number
}

/** A turning point, from the player's side, on the video. */
export interface RecapTurningPoint extends DescribedSwing {
  gameMs: number
  videoMs: number
  /** Its glyph, from the moments' set. */
  icon: MomentKind
  /** A kill's two players (1 to 10, the game's numbering); null for an objective. */
  killerId: number | null
  victimId: number | null
}

export interface RecapWinProbability {
  curve: RecapCurvePoint[]
  /** The largest swings, largest first. */
  turningPoints: RecapTurningPoint[]
}

/** The curve's value at `videoMs`: linear between its points, the nearest outside them. */
export function curveAt(curve: RecapCurvePoint[], videoMs: number): number {
  if (!curve.length) return 0.5
  if (videoMs <= curve[0]!.videoMs) return curve[0]!.p
  const upper = curve.findIndex(point => point.videoMs >= videoMs)
  if (upper === -1) return curve.at(-1)!.p
  const from = curve[upper - 1]!
  const to = curve[upper]!
  const span = to.videoMs - from.videoMs
  return span > 0 ? from.p + (to.p - from.p) * (videoMs - from.videoMs) / span : to.p
}
