import type { RuneImportRefusal } from '~/generated/shell'
import type { KitRunePage } from '~/types/kit'
import { useClientAction } from '~/composables/useClientAction'
import { shell } from '~/utils/shell'

/**
 * The rune import button's one call (#1678): the page on screen pushed into
 * the client as the TrueMain page, and selected. Only ever run on a click —
 * the shell's write path is built on that rule (`lcu::runes`).
 */
export function useRuneImport() {
  const { state } = useLcuState()

  /** The client has to be there to take the page. */
  const available = computed(() => state.value.connected)

  const { pending, done, run: importRunes } = useClientAction<[KitRunePage, string], RuneImportRefusal>(async (page, champion) => {
    await shell.importRunes(champion, page)
    return { title: 'Runes imported', description: 'The TrueMain page is selected in the client.' }
  }, {
    failure: 'Could not import the runes',
    refusals: {
      'no-slot': {
        title: 'No free rune page',
        description: 'Delete one of your rune pages in the client, then import again. TrueMain never deletes a page it did not create.',
      },
    },
  })

  return { available, pending, done, importRunes }
}
