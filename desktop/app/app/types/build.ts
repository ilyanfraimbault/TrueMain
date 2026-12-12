import type {
  BuildItemSetReadModel,
  BuildRunePageReadModel,
  BuildSkillOrderReadModel,
  BuildSummonerSpellsReadModel,
  BuildTreeNodeReadModel,
  CompositionBuildRequest as CompositionBuildBody,
  CompositionSlotInput,
} from '#shared/contract/api'

/** The six blocks of the core view, whichever endpoint they came from. */
export interface BuildCoreView {
  itemPath: BuildItemSetReadModel | null
  boots: BuildItemSetReadModel | null
  starterItems: BuildItemSetReadModel | null
  summonerSpells: BuildSummonerSpellsReadModel | null
  skillOrder: BuildSkillOrderReadModel | null
  runePage: BuildRunePageReadModel | null
}

/**
 * One build a build view can show — the one computed for the draft, or one of
 * the champion's lane builds — in the shape the view draws, whichever
 * endpoint it came from.
 */
export interface BuildOption {
  /** `draft`, or `lane-{firstItemId}-{keystoneId}` — the site groups lane builds by both. */
  key: string
  core: BuildCoreView
  firstItemId: number
  keystoneId: number | null
  buildTree: BuildTreeNodeReadModel[]
  games: number
  winRate: number | null
  /** The draft's build fell back to the lane's standard one: the matchup was never recorded. */
  standard?: boolean
}

/** A contract request with the fields `K` always set: the app fills what the contract leaves optional. */
type Filled<T, K extends keyof T> = Omit<T, K> & { [P in K]-?: NonNullable<T[P]> }

/** One known pick of the draft. */
export type CompositionSlot = Filled<CompositionSlotInput, 'championId' | 'position'>

/**
 * The draft's `POST /champions/{id}/composition-build` body as the app builds it: every pick
 * seated, the lane set — the contract's request with those left optional filled. `player`, a
 * Riot ID, samples only that player's games — a true main's own draft build (#1987).
 */
export type CompositionBuildRequest = Omit<Filled<CompositionBuildBody, 'position'>, 'allies' | 'enemies'> & {
  allies: CompositionSlot[]
  enemies: CompositionSlot[]
}
