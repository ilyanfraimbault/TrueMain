import type { InjectionKey, Ref } from 'vue'
import type { Choices, Refusal } from '~/generated/shell'
import type { DraftState, TeamSlot } from '~/types/lcu'
import { positionLabel } from '#shared/utils/positions'
import { shell } from '~/utils/shell'
import { useActionToast } from '#common/composables/useActionToast'

/** The two writes the app makes to champion select — on a click, never on its own. */
export type ChampSelectKind = 'pick' | 'ban'

/** Whether a champion can be written right now, and if not, the reason the control shows. */
export interface Availability {
  allowed: boolean
  reason: string | null
}

/** The shell's refusals (`lcu::champ_select::Refusal`), in the player's words. */
const REFUSALS: Record<Refusal, (champion: string) => { title: string, description: string }> = {
  'not-your-turn': () => ({ title: 'Not your turn', description: 'The client has no ban or pick of yours open right now. Nothing was sent.' }),
  'not-pickable': champion => ({ title: `${champion} is not available`, description: 'The client does not let you pick it: not owned, disabled or already taken.' }),
  'not-bannable': champion => ({ title: `${champion} cannot be banned`, description: 'It is already banned or picked.' }),
  'hover-mismatch': champion => ({ title: 'Your selection changed', description: `The client no longer shows ${champion} selected. Nothing was sent.` }),
  'client-refused': () => ({ title: 'The client refused', description: 'Your turn probably ended, or the draft moved on. Nothing was changed.' }),
}

const KEY: InjectionKey<ReturnType<typeof create>> = Symbol('champ-select-actions')

/**
 * Select and commit from the draft screen, as in the client, twin of
 * `useRuneImport`: a click on a champion hovers it on our open pick or ban
 * (the selection), and one button commits what the client shows hovered —
 * "Lock in" or "Ban". Every write is the player's own click, the shell
 * re-checks it against the client before sending, and a refused commit is said
 * in a toast — never retried. A hover says nothing: it is a selection, made
 * and remade click after click, and the card it lands on already shows it.
 *
 * The draft screen creates it (`provideChampSelectActions`); the controls under
 * it share that one instance (`useChampSelectActions`).
 */
export function provideChampSelectActions(draft: Ref<DraftState>) {
  const actions = create(draft)
  provide(KEY, actions)
  return actions
}

export function useChampSelectActions() {
  const actions = inject(KEY, null)
  if (!actions) throw new Error('useChampSelectActions needs the draft screen above it')
  return actions
}

function create(draft: Ref<DraftState>) {
  const toast = useActionToast()
  const { nameOf } = useChampionStatics()

  const choices = ref<Choices>({ writable: false, pickable: null, bannable: null })
  /** The write in flight, so its control spins and no second one starts. */
  const pending = ref<{ kind: ChampSelectKind | 'commit', championId: number } | null>(null)

  const action = computed(() => draft.value.myAction?.inProgress ? draft.value.myAction : null)
  /** The planning phase: a click declares our pick, no turn of ours is open. */
  const planning = computed(() => draft.value.click === 'pick' && action.value === null)

  /** What a click on a champion writes right now, if anything (the shell's rule). */
  const kind = computed<ChampSelectKind | null>(() => draft.value.click)

  /**
   * The champion the client shows selected for what a click writes — our pick
   * (or its planning intent), or our open ban: the one the commit button commits.
   */
  const hovered = computed(() => {
    if (kind.value === 'ban') return action.value?.kind === 'ban' ? action.value.championId || null : null
    return draft.value.hoveredPick
  })

  /** The commit button can complete `hovered`: our pick or ban is open and carries it. */
  const canCommit = computed(() => {
    if (kind.value === 'ban') return action.value?.kind === 'ban' && hovered.value !== null
    return kind.value === 'pick' && draft.value.canLock
  })

  /** Whose turn it is, for the strip over the draft. `null` when the draft is no longer about ours. */
  const turnLabel = computed(() => {
    if (action.value?.kind === 'ban') return 'Your ban'
    if (action.value?.kind === 'pick') return 'Your pick'
    if (planning.value) return 'Declare your pick'
    const next = draft.value.myNextAction
    const turns = draft.value.turnsUntilMyAction
    if (!next || turns === null) return null
    const what = next.kind === 'ban' ? 'Your ban' : 'Your pick'
    return turns <= 1 ? `${what} is next` : `${what} in ${turns} turns`
  })

  /** An ally showing `championId` as their pick intent, not yet locked. */
  function allyHovering(championId: number): TeamSlot | null {
    return draft.value.myTeam.find(slot => !slot.isMe && !slot.locked && slot.championId === championId) ?? null
  }

  /** "your Jungle", or "an ally" in queues without lanes. */
  function allyName(slot: TeamSlot) {
    const lane = positionLabel(slot.position, { short: true })
    return lane ? `your ${lane}` : 'an ally'
  }

  const capitalize = (text: string) => text.charAt(0).toUpperCase() + text.slice(1)

  const banned = computed(() => new Set([...draft.value.allyBans, ...draft.value.enemyBans]))
  const picked = computed(() => new Set([
    ...draft.value.myTeam.filter(slot => slot.locked && slot.championId !== null).map(slot => slot.championId!),
    ...draft.value.enemyChampions,
  ]))

  function availability(championId: number): Availability {
    const blocked = (reason: string) => ({ allowed: false, reason })
    if (!kind.value) return blocked(turnLabel.value ? `Not your turn — ${turnLabel.value.toLowerCase()}` : 'Not your turn')
    if (banned.value.has(championId)) return blocked('Banned')
    if (picked.value.has(championId)) return blocked('Already picked')
    const listed = kind.value === 'pick' ? choices.value.pickable : choices.value.bannable
    if (listed && !listed.includes(championId)) {
      if (kind.value === 'pick') return blocked('Not owned or disabled')
      // The client never lets a team ban what one of its own declared: name who, not a bare refusal.
      const ally = allyHovering(championId)
      return blocked(ally ? `${capitalize(allyName(ally))}'s pick` : 'Cannot be banned')
    }
    if (hovered.value === championId) return blocked('Hovered in the client')
    return { allowed: true, reason: null }
  }

  async function send(command: 'champSelectHover' | 'champSelectLock', kind: ChampSelectKind, championId: number) {
    await shell[command](kind, championId)
  }

  function refused(error: unknown, championId: number) {
    const message = String(error)
    const known = REFUSALS[message as Refusal]?.(nameOf(championId))
    if (known) toast.warning(known.title, known.description)
    else toast.failure('Nothing was sent to the client', message)
  }

  /** One write, from one click: no queue, no retry. `say` tells a refusal; a hover stays silent. */
  async function run(kind: ChampSelectKind | 'commit', championId: number, write: () => Promise<void>, say: boolean) {
    if (pending.value) return
    pending.value = { kind, championId }
    try {
      await write()
    }
    catch (error) {
      if (say) refused(error, championId)
    }
    finally {
      pending.value = null
      void refresh()
    }
  }

  /** Hover `championId` on our open pick or ban — the planning phase's intent included. Silent, refused or not. */
  function hover(championId: number) {
    const current = kind.value
    if (!current) return
    return run(current, championId, () => send('champSelectHover', current, championId), false)
  }

  /** Lock in, or ban, the champion the client shows hovered on our open action — nothing else. */
  function commit() {
    const current = kind.value
    const championId = hovered.value
    if (!current || !canCommit.value || championId === null) return
    return run('commit', championId, () => send('champSelectLock', current, championId), true)
  }

  /** What the client lets the player pick and ban now; read again whenever the draft moves. */
  async function refresh() {
    try {
      choices.value = await shell.champSelectChoices()
    }
    catch {
      choices.value = { ...choices.value, pickable: null, bannable: null }
    }
  }

  watch(() => [
    draft.value.myAction?.id,
    draft.value.myAction?.inProgress,
    draft.value.timerPhase,
    draft.value.allyBans.length + draft.value.enemyBans.length,
    picked.value.size,
  ].join(':'), refresh, { immediate: true })

  return { writable: computed(() => choices.value.writable), kind, hovered, canCommit, turnLabel, pending, availability, allyHovering, allyName, hover, commit }
}
