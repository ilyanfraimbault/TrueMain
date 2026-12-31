import type { DamageProfile, TeamDamage } from '~/utils/damage-profile'
import { teamDamage } from '~/utils/damage-profile'

/**
 * The draft's damage reading: the team bars in champion select and the
 * note on a suggested pick, on the same rules as the damage axes of the
 * item-context fold, so what the player sees and what the build advice was
 * measured against cannot disagree. Held to the C# by a shared fixture
 * (`backend/tests/TrueMain.UnitTests/Fixtures/team-damage-share.json`).
 */

/** The damage bands of `DraftAxisThresholds` (C#), restated: the fixture test fails if either side moves. */
export const DAMAGE_THRESHOLDS = {
  enemyMagicShareLow: 0.30,
  enemyMagicShareHigh: 0.55,
  enemyPhysicalShareLow: 0.35,
  enemyPhysicalShareHigh: 0.65,
  allyMagicShareLow: 0.30,
  allyMagicShareHigh: 0.55,
} as const

export type DamageBand = 'Low' | 'Mid' | 'High'

/** `DraftAxisEvaluator.AddBand`: below the low edge is Low, at or above the high edge is High. */
export function band(value: number, low: number, high: number): DamageBand {
  return value < low ? 'Low' : value >= high ? 'High' : 'Mid'
}

/**
 * Whether a team's split may be stated, by `DraftSide.IsUsable`: something
 * measured, and at most one pick unmeasured. Two unknowns turn the share into
 * a guess, and the bar then shows no figure rather than a wrong one.
 */
export function isUsable(team: TeamDamage | null): team is TeamDamage {
  return team !== null && team.measured > 0 && team.unmeasured <= 1
}

export type DamageKind = 'physical' | 'magic' | 'true'

/** The type a team deals most of, and its share. */
export function dominant(team: TeamDamage): { kind: DamageKind, share: number } {
  const kinds: { kind: DamageKind, share: number }[] = [
    { kind: 'physical', share: team.physicalShare },
    { kind: 'magic', share: team.magicShare },
    { kind: 'true', share: team.trueShare },
  ]
  return kinds.reduce((best, next) => (next.share > best.share ? next : best))
}

/** How many measured allies a note needs: one ally's damage type is not "your team". */
const NOTE_MIN_ALLIES = 2

export interface DamageNote {
  /** The damage the pick adds. */
  adds: 'physical' | 'magic'
  text: string
}

/**
 * What a candidate does to our team's damage mix, said only when it answers
 * a one-sided team: the team sits at one end of the ally magic-damage axis
 * and the candidate at the other. A note, never a score — the ranking stays
 * the endpoint's measured deltas; a flex champion's blended split is
 * an expectation, not an answer, so it gets none.
 */
export function damageNote(allies: (DamageProfile | null)[], candidate: DamageProfile | null): DamageNote | null {
  if (candidate?.source !== 'measured' || candidate.flexDamage || candidate.magicShare === null) return null
  const team = teamDamage(allies)
  if (!isUsable(team) || team.measured < NOTE_MIN_ALLIES) return null

  const { allyMagicShareLow: low, allyMagicShareHigh: high } = DAMAGE_THRESHOLDS
  const teamBand = band(team.magicShare, low, high)
  const pickBand = band(candidate.magicShare, low, high)
  if (teamBand === 'Low' && pickBand === 'High') return { adds: 'magic', text: 'Adds magic damage — your team is mostly physical' }
  if (teamBand === 'High' && pickBand === 'Low') return { adds: 'physical', text: 'Adds physical damage — your team is mostly magic' }
  return null
}
