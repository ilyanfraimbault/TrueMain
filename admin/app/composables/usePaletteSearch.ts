import type { CommandPaletteGroup, CommandPaletteItem } from '@nuxt/ui'
import type { ChampionStaticListItem } from '#site-shared/types/static-data'
import type { PersonaListRowReadModel } from '#site-shared/contract/api'
import { computed, ref, shallowRef, watch } from 'vue'
import { STATIC_CHAMPIONS_KEY } from '~/composables/useChampionStatic'
import { buildSearchGroups } from '~/utils/navigation'
import { entitySearchGroups, isEntityTerm, PERSONA_RESULT_LIMIT } from '~/utils/palette-search'

/**
 * The ⌘K palette's groups for the typed term: the entity groups of
 * `utils/palette-search.ts` above the pages of `utils/navigation.ts`.
 *
 * Riot IDs, match IDs and champions are recognised on every keystroke; the known
 * players need the ops API, so that call waits for the term to settle and is never
 * sent under `ENTITY_SEARCH_MIN_LENGTH` characters. The champion list is loaded on
 * the first such term rather than with the layout, through the data key
 * `useChampionStatic` reads.
 */
export function usePaletteSearch(debounceMs = 250) {
  const term = ref('')
  const settled = refDebounced(term, debounceMs)
  const personas = shallowRef<readonly PersonaListRowReadModel[]>([])
  const personasTerm = ref('')
  const champions = shallowRef<readonly ChampionStaticListItem[]>([])
  const loading = ref(false)
  const pages = buildSearchGroups()
  const storedChampions = useNuxtData<ChampionStaticListItem[]>(STATIC_CHAMPIONS_KEY).data

  let championsRequested = false
  async function loadChampions() {
    if (championsRequested) {
      return
    }
    championsRequested = true
    if (storedChampions.value) {
      champions.value = storedChampions.value
      return
    }
    try {
      const list = await $fetch<ChampionStaticListItem[]>('/api/static/champions')
      storedChampions.value = list
      champions.value = list
    }
    catch {
      // No champion group this time; the next term retries.
      championsRequested = false
    }
  }

  // Answers can land out of order; only the one for the latest term is kept.
  let latest = 0
  watch(settled, async (value) => {
    const search = value.trim()
    const request = ++latest
    if (!isEntityTerm(search)) {
      personas.value = []
      loading.value = false
      return
    }
    void loadChampions()
    loading.value = true
    try {
      // A one-shot rather than `useOps`: it fires per settled term and its answer only
      // lives while the palette is open, so it stays out of the data cache.
      const page = await opsCall('get', '/personas', { query: { search, pageSize: PERSONA_RESULT_LIMIT } })
      if (request === latest) {
        personas.value = page.personas
        personasTerm.value = search
      }
    }
    catch {
      if (request === latest) {
        personas.value = []
      }
    }
    finally {
      if (request === latest) {
        loading.value = false
      }
    }
  })

  const groups = computed<CommandPaletteGroup<CommandPaletteItem>[]>(() => [
    ...entitySearchGroups(term.value, {
      // While the term moves, the last answer stays up as long as one term extends
      // the other (`fak` → `faker`): blanking it on every keystroke would flicker.
      personas: related(term.value.trim(), personasTerm.value) ? personas.value : [],
      champions: champions.value,
    }),
    ...pages,
  ])

  return { term, groups, loading }
}

function related(current: string, answered: string): boolean {
  const a = current.toLowerCase()
  const b = answered.toLowerCase()
  return b !== '' && (a.startsWith(b) || b.startsWith(a))
}
