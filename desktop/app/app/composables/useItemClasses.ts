import type { ItemClassMap } from '~/utils/kit-items'
import { useKeyedRead } from '~/composables/useKeyedRead'

interface ItemClassesResponse {
  patch: string
  items: { itemId: number, classes: string[] }[]
}

/**
 * The in-game shop's class of every item (Fighter, Marksman, …), read from the
 * API once per patch — the game data it comes from is too large for the app to
 * read itself. Empty until it answers, and after a failure, which the next
 * patch read retries: the item picker then simply offers no class filter.
 */
export function useItemClasses() {
  const { patch } = useChampionStatics()
  const reads = useKeyedRead<ItemClassMap>('item-classes')

  watch(patch, (version) => {
    if (version) {
      void reads.load(version, async () => {
        const answer = await apiGet<ItemClassesResponse>('/items/classes', { patch: version }, { background: true })
        return Object.fromEntries(answer.items.map(item => [item.itemId, item.classes]))
      })
    }
  }, { immediate: true })

  const classes = computed<ItemClassMap>(() => reads.answerOf(patch.value) ?? {})

  return { classes }
}
