import type { Ref } from 'vue'
import { computed, ref } from 'vue'
import type { LibraryItem } from '~/utils/recording-library'
import { bulkFavouriteText, rangeKeys, selectedItems, selectionKey } from '~/utils/recording-selection'

/**
 * The Recordings page's selection mode, for the cards in `order` (the
 * page's order, filters applied). Not kept across pages, unlike the filters.
 * Only what is shown counts: `picked` is the selection among `order`, and it is
 * what `deletePicked` hands to `deleteItems`, which returns the items it could
 * not delete — those stay selected, and the mode closes only on full success.
 * `favouritePicked` favourites the clips (or the reverse, once all of them are)
 * and stays in the mode.
 */
export function useRecordingSelection(
  order: Ref<LibraryItem[]>,
  deleteItems: (items: LibraryItem[]) => Promise<LibraryItem[]>,
  favouriteItems: (items: LibraryItem[], favorite: boolean) => Promise<LibraryItem[]>,
) {
  const selecting = ref(false)
  const selected = ref(new Set<string>())
  const anchor = ref<string | null>(null)
  const picked = computed(() => selectedItems(order.value, selected.value))

  const isSelected = (item: LibraryItem) => selecting.value && selected.value.has(selectionKey(item))

  /** One card on or off; with `range`, every card from the last one toggled to this one on. */
  function toggle(item: LibraryItem, range: boolean) {
    const key = selectionKey(item)
    const next = new Set(selected.value)
    if (range && anchor.value !== null) for (const each of rangeKeys(order.value.map(item => selectionKey(item)), anchor.value, key)) next.add(each)
    else if (next.has(key)) next.delete(key)
    else next.add(key)
    selected.value = next
    anchor.value = key
  }

  const selectAll = () => (selected.value = new Set(order.value.map(item => selectionKey(item))))
  const clear = () => (selected.value = new Set())

  function stop() {
    selecting.value = false
    selected.value = new Set()
    anchor.value = null
  }

  async function deletePicked() {
    const failed = await deleteItems(picked.value)
    if (failed.length) selected.value = new Set(failed.map(item => selectionKey(item)))
    else stop()
  }

  /** Only the cards not already in the state asked for are written. */
  async function favouritePicked() {
    const { favorite } = bulkFavouriteText(picked.value)
    const changed = picked.value.filter(item => item.favorite !== favorite)
    if (changed.length) await favouriteItems(changed, favorite)
  }

  return { selecting, picked, isSelected, toggle, selectAll, clear, stop, deletePicked, favouritePicked }
}
