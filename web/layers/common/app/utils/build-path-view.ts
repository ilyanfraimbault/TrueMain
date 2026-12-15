/**
 * The build path as the next-item panels draw it (`game/GameBuildPath`): the next
 * item's components, each owned, bought now with the gold in hand, or later. The
 * app walks it from the gold it reads (`desktop/app/app/utils/build-path.ts`);
 * `/download` draws a sample of it.
 */

/** Where a component stands for the gold in hand. */
export type PathState = 'owned' | 'buy' | 'later'

export interface PathTile {
  itemId: number
  /** What it costs from here — its price less the parts of it already held; 0 when owned. */
  cost: number
  state: PathState
  /**
   * Bought now only if the gold the API floors to 50 hides enough: the sum
   * the walk reached sits inside that step. Said "≈" rather than promised.
   */
  approx: boolean
  /** Share of the mains that bought it at this rank, when measured. */
  share: number | null
}

/** A component of the path: one tile, or — for an intermediate being started — its own parts. */
export interface PathEntry extends PathTile {
  /** The intermediate's parts, in the mains' order, when it is shown open; empty otherwise. */
  parts: PathTile[]
}

export interface BuildPath {
  entries: PathEntry[]
  /** False when the order is the recipe's: too few games, or an API too old to send the order. */
  measured: boolean
}
