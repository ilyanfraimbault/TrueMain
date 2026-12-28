import type { ItemSetRefusal } from '~/generated/shell'
import type { BuildOption } from '~/types/build'
import { hasItems, itemSetBuild, situationalFromTree } from '~/utils/item-set'
import { shell } from '~/utils/shell'
import type { Refusals } from '~/composables/useClientAction'
import { useClientAction } from '~/composables/useClientAction'

/** A build with nothing to write, refused here as the shell would refuse it. */
export const EMPTY_BUILD: ItemSetRefusal = 'empty-build'

/** The build the button imports, and whose it is. */
export interface ItemSetSubject {
  championId: number
  champion: string
  build: BuildOption
}

/**
 * The item set import button's one call: the build on screen written
 * into the client as the one TrueMain item set, replacing the previous one.
 * Only ever run on a click — the shell's write path is built on that rule
 * (`lcu::item_sets`).
 */
export function useItemSetImport() {
  const { state } = useLcuState()
  const { items } = useStaticData()

  /** The client has to be there to take the set. */
  const available = computed(() => state.value.connected)

  const { pending, done, run: importItemSet } = useClientAction<[ItemSetSubject], ItemSetRefusal>(async ({ championId, champion, build: shown }) => {
    const situational = situationalFromTree(shown.buildTree, shown.core.itemPath?.itemIds ?? [])
    const build = itemSetBuild(shown.core, situational, itemId => itemId in items.value)
    if (!hasItems(build)) throw new Error(EMPTY_BUILD)
    await shell.importItemSet(championId, champion, build)
    return { title: 'Items imported', description: `The TrueMain item set is in the shop for ${champion}.` }
  }, ITEM_SET_IMPORT)

  return { available, pending, done, importItemSet }
}

/** How an item set import fails, in the player's words — the shell's refusals (`itemsets.rs`) — shared with a kit's (`useKitImport`). */
export const ITEM_SET_IMPORT: { failure: string, refusals: Refusals<ItemSetRefusal> } = {
  failure: 'Could not import the items',
  refusals: {
    'read-failed': {
      title: 'Could not read your item sets',
      description: 'Nothing was written. Try again once the client has finished loading.',
      failed: true,
    },
    'sets-changed': {
      title: 'Check your item sets',
      description: 'The TrueMain set was written, but your own sets no longer read the same in the client.',
    },
    'empty-build': {
      title: 'Nothing to import',
      description: 'This build has no item to put in a set.',
    },
  },
}
