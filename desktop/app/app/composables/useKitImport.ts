import { isChampSelect } from '~/utils/gameflow'
import type { Kit } from '~/types/kit'
import { EMPTY_BUILD, ITEM_SET_IMPORT } from '~/composables/useItemSetImport'
import { useClientAction } from '~/composables/useClientAction'
import { kitItemSetBlocks } from '~/utils/item-set'
import { shell } from '~/utils/shell'

/**
 * A kit's two writes beyond the rune page (#2185), each the twin of a build's
 * import and only ever run on its click: the kit's tree as the one TrueMain
 * item set — one block per path, after the starter and the boots — and its
 * summoner spells into the player's champion select (`my-selection`). The
 * rune page goes through the build's own import (`useRuneImport`), into the
 * same TrueMain page. One write at a time.
 */
export function useKitImport() {
  const { state } = useLcuState()
  const { items } = useStaticData()

  const available = computed(() => state.value.connected)
  /** Spells can only be written while a champion select runs. */
  const inChampSelect = computed(() => state.value.connected && isChampSelect(state.value.phase))

  const itemSet = useClientAction(async (kit: Kit, champion: string) => {
    const name = (itemId: number) => items.value[itemId]?.name ?? `Item ${itemId}`
    const blocks = kitItemSetBlocks(kit, name, itemId => itemId in items.value)
    if (blocks.length === 0) throw new Error(EMPTY_BUILD)
    await shell.importKitItemSet(kit.championId, champion, blocks)
    return { title: 'Items imported', description: `Your kit is the TrueMain item set for ${champion}.` }
  }, ITEM_SET_IMPORT)

  const spells = useClientAction(async (kit: Kit) => {
    await shell.champSelectSpells(kit.spells[0], kit.spells[1])
    return { title: 'Spells set', description: 'Your kit\'s summoner spells are set in champion select.' }
  }, {
    failure: 'Could not set the spells',
    // What the shell answers outside champion select (`lcu::Refusal::NotYourTurn`).
    refusals: { 'not-your-turn': { title: 'Not in champion select', description: 'Spells can be set once a champion select runs. Nothing was sent.' } },
  })

  const pending = computed(() => (itemSet.pending.value ? 'items' : spells.pending.value ? 'spells' : null))

  const importItems = (kit: Kit, champion: string) => (pending.value ? Promise.resolve() : itemSet.run(kit, champion))
  const importSpells = (kit: Kit) => (pending.value ? Promise.resolve() : spells.run(kit))

  return { available, inChampSelect, pending, importItems, importSpells }
}
