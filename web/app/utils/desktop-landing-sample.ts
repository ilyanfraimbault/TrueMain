import type { NextItemOrderStepReadModel } from '#shared/contract/api'
import type { BuildPath } from '#common/utils/build-path-view'
import type { Moment, MomentCast } from '#common/utils/recording-moments'
import type { RecapWinProbability } from '#common/utils/recording-curve'
import { winProbability } from '#common/utils/win-probability'

/**
 * What `/download` feeds the app's own components with (`web/layers/common`): the
 * shape of the app's overlay preview sample (`desktop/app/app/utils/overlay-sample.ts`),
 * moved to the real game the page shows under them (`public/desktop/game.webp`, one
 * of our own Yone games at 13:23) so no panel contradicts the HUD beside it: our
 * champion, the clock, the creep score. The values are a sample all the same; the
 * layout and wording are the components'.
 */

/** Game clock of the sample, in seconds (13:23, the frame's). */
export const SAMPLE_CLOCK = 803

/**
 * The next item the sample shows, the gold in hand, and what it still needs:
 * Infinity Edge (3500) less the Cloak of Agility held (600) less 1500 in hand.
 */
export const SAMPLE_NEXT_ITEM = { itemId: 3031, gold: 1500, missing: 1400 } as const

/**
 * Its build path: the components in the order the mains buy them, each
 * owned, bought now with the gold in hand, or later — the Cloak held, the B. F.
 * Sword (1300) within the 1500, the Pickaxe (875) past it. Prices are the shop's.
 */
const tile = (itemId: number, cost: number, state: 'owned' | 'buy' | 'later') => ({ itemId, cost, state, approx: false, share: null, parts: [] })
export const SAMPLE_BUILD_PATH: BuildPath = {
  measured: true,
  entries: [tile(1018, 0, 'owned'), tile(1038, 1300, 'buy'), tile(1037, 875, 'later')],
}

/**
 * The build row under it, as the app's sample draws it: an item and the boots
 * done, the next item ringed, the rest still to come.
 */
export const SAMPLE_BUILD_ORDER: NextItemOrderStepReadModel[] = [
  { itemId: 6672, isBoots: false, state: 'Completed' },
  { itemId: 3006, isBoots: true, state: 'Completed' },
  { itemId: SAMPLE_NEXT_ITEM.itemId, isBoots: false, state: 'Next' },
  { itemId: 3036, isBoots: false, state: 'Upcoming' },
  { itemId: 3072, isBoots: false, state: 'Upcoming' },
  { itemId: 3026, isBoots: false, state: 'Upcoming' },
]

/** Our creep score and gold at each whole minute the shell keeps (`live_client::pace`). */
export const SAMPLE_PACE = [
  { minute: 3, cs: 15, gold: 1311 },
  { minute: 5, cs: 31, gold: 2207 },
  { minute: 8, cs: 55, gold: 3674 },
  { minute: 10, cs: 75, gold: 4310 },
  { minute: 13, cs: 99, gold: 5720 },
]

/** The tier reference beside the pace: the median of Diamond games at each minute. */
export const SAMPLE_PACE_REFERENCE = {
  tier: 'DIAMOND',
  cs: { median: 7.1, standing: 'above' as const },
  gold: { median: 432, standing: 'within' as const },
  csCurve: [{ minute: 3, value: 4.6 }, { minute: 5, value: 5.9 }, { minute: 8, value: 6.5 }, { minute: 10, value: 6.9 }, { minute: 13, value: 7.1 }],
}

/**
 * The objectives strip's sample at 13:23: a drake
 * each side, the Rift turned Infernal so the next one is named, due at 16:00; the
 * grubs gone, so the Herald counts down to 15:00, and Baron, due at 20:00, waits
 * on the Herald. Each spawn is a game time, in seconds, as the shell sends it.
 */
export const SAMPLE_OBJECTIVES = {
  drakes: { ally: ['cloud'], enemy: ['infernal'] },
  next: 'infernal',
  spawns: { dragon: 960, herald: 900, baron: 1200 },
} as const

/**
 * Our side's chance to win in the sample, from the model the overlay itself
 * runs (`#common/utils/win-probability`): every lane even, three turrets against
 * one, a drake each.
 */
export function sampleWinProbability(): number {
  const dragons = (side: 'ally' | 'enemy') => SAMPLE_OBJECTIVES.drakes[side].length
  const side = (turrets: number, count: number) => ({ turrets, inhibitorsDown: 0, dragons: count, baron: false, elder: false })
  return winProbability({ leads: [], ours: side(3, dragons('ally')), theirs: side(1, dragons('enemy')), clock: SAMPLE_CLOCK })
}

/** A champion's square icon on Data Dragon, from its key (`Ahri`); null until the patch is known. */
export function championIconUrl(key: string, patch: string | null | undefined): string | null {
  return patch ? `https://ddragon.leagueoflegends.com/cdn/${patch}/img/champion/${key}.png` : null
}

/** The game's own minimap icons, as the app reads them. */
export const MINIMAP_ICONS = 'https://raw.communitydragon.org/latest/game/assets/ux/minimap/icons'

/** The champions of the recorded game the recap shows (Data Dragon ids), by the key their art is filed under. */
const CHAMPIONS: Record<number, string> = { 777: 'Yone', 61: 'Orianna', 81: 'Ezreal', 111: 'Nautilus' }

/** Who played what in the recording: our Yone, and the three he took down in the triple kill (participants 6 to 8). */
export const SAMPLE_CAST: MomentCast = { playerChampionId: 777, champions: new Map([[6, 61], [7, 81], [8, 111]]) }

/** A cast champion's name and square portrait, as the app's statics give them; no portrait until the patch is known. */
export function sampleChampion(championId: number, patch: string | null) {
  const key = CHAMPIONS[championId] ?? ''
  return { name: key, portrait: key ? championIconUrl(key, patch) : null }
}

/** The recording's length, ms: a 31:40 game. */
export const RECAP_LENGTH_MS = 1_900_000

const moment = (kind: Moment['kind'], seconds: number, extra: Partial<Moment> = {}): Moment =>
  ({ kind, videoMs: seconds * 1000, endVideoMs: seconds * 1000, kills: kind === 'kill' ? 1 : 0, ally: null, killerId: null, victimIds: [], dragon: null, ...extra })

/**
 * The recording's moments, as the shell keeps them: the player's kills, deaths
 * and assists, both sides' objectives, and one press of the mark key. The
 * scene opens the tooltip of the triple kill at 13:15.
 */
export const RECAP_MOMENTS: Moment[] = [
  moment('kill', 228),
  moment('death', 368),
  moment('grubs', 374, { ally: true }),
  moment('kill', 560),
  moment('dragon', 570, { ally: true, dragon: 'cloud' }),
  moment('dragon', 627, { ally: false, dragon: 'infernal' }),
  moment('assist', 760),
  moment('kill', 795, { kills: 3, endVideoMs: 803_000, victimIds: [6, 7, 8] }),
  moment('dragon', 815, { ally: true, dragon: 'infernal' }),
  moment('tower', 950, { ally: false }),
  moment('death', 1045),
  moment('kill', 1102),
  moment('herald', 1216, { ally: true }),
  moment('kill', 1292),
  moment('kill', 1349, { kills: 2 }),
  moment('marked', 1460, { windowMs: 30_000 }),
  moment('baron', 1577, { ally: true }),
]

/** Our side's chance across the recording, 0..1 at each minute, and its turning points, each at its moment's instant. */
const CURVE = [0.5, 0.5, 0.52, 0.49, 0.46, 0.44, 0.47, 0.53, 0.58, 0.57, 0.55, 0.51, 0.48, 0.56, 0.61, 0.6, 0.63, 0.58, 0.54, 0.57, 0.64, 0.7, 0.68, 0.72, 0.79, 0.76, 0.82, 0.88, 0.93, 0.97, 1, 1]
const swing = (seconds: number, label: string, icon: Moment['kind'], victimId: number | null = null) => {
  const minute = Math.ceil(seconds / 60)
  const delta = CURVE[minute]! - CURVE[minute - 1]!
  return { label, ours: delta >= 0, delta, gold: null, gameMs: seconds * 1000, videoMs: seconds * 1000, icon, killerId: null, victimId }
}
export const RECAP_WIN_PROBABILITY: RecapWinProbability = {
  curve: CURVE.map((p, minute) => ({ videoMs: minute * 60_000, p })),
  turningPoints: [swing(1577, 'Your Baron', 'baron'), swing(795, 'Your Yone killed Orianna', 'kill', 6), swing(627, 'Enemy Infernal Drake', 'dragon'), swing(1349, 'Your Yone killed Ezreal', 'kill', 7)],
}

/** The clips saved from the game before the scene, each with where it came from, and the one the scene cuts. */
export const RECAP_SAVED = [
  { id: 'kill-dragon', title: 'Kill + Dragon', startMs: 552_000, endMs: 583_000, favorite: true, origin: { icon: 'i-lucide-sparkles', label: 'Automatic clip' } },
  { id: 'double-kill', title: 'Double kill', startMs: 1_336_000, endMs: 1_355_000, favorite: false, origin: { icon: 'i-lucide-bookmark', label: 'Marked in game' } },
]
export const RECAP_NEW_CLIP = { id: 'triple-kill', title: 'Triple kill on Yone', startMs: 768_000, endMs: 813_000, favorite: false, origin: { icon: 'i-lucide-scissors', label: 'Clip' } }
