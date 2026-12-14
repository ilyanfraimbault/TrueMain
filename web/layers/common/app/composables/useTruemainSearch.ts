import { useTimeoutFn } from '@vueuse/core'
import type { SearchPlayerReadModel, SearchResponse, SearchResultReadModel } from '#shared/contract/api'
import { useLatestRequest } from '#common/composables/useLatestRead'

/**
 * Below this many characters the backend won't search, so neither do we.
 * Keep in sync with `MinQueryLength` in the backend's SearchQueryService.cs —
 * there's no shared contract enforcing it, so a change on one side must be
 * mirrored on the other.
 */
export const SEARCH_MIN_LENGTH = 2

/**
 * The most matches the backend returns for one query. Keep in sync with
 * `MaxLimit` in the backend's SearchQueryService.cs, like the floor above.
 */
export const SEARCH_MAX_LIMIT = 25

/** Idle time after the last keystroke before a search fires. */
export const SEARCH_DEBOUNCE_MS = 250

/**
 * The game-name portion of a query — the part before `#`, trimmed. Pure so the
 * min-length logic is unit-testable without the Nuxt runtime.
 */
export function searchNamePart(term: string): string {
  const trimmed = term.trim()
  const hash = trimmed.indexOf('#')
  return (hash >= 0 ? trimmed.slice(0, hash) : trimmed).trim()
}

/** Whether a query's name part is below the searchable floor. */
export function isQueryTooShort(term: string): boolean {
  return searchNamePart(term).length < SEARCH_MIN_LENGTH
}

type SearchStatus = 'idle' | 'pending' | 'success' | 'error'

/**
 * Debounced truemain name/tag lookup. Watches a reactive search term, waits
 * for typing to settle, then hits `GET /truemains/search` through the host's
 * `useApiFetch` (the site's proxy, or the desktop app's shell). Responses go
 * through `useLatestRequest`, so a slow request that resolves after a newer
 * keystroke is dropped and the list never flickers back to an old result.
 *
 * Purely client-side — there's no SSR value to hydrate for a search box, and
 * the term only exists once the user starts typing.
 *
 * `limit` asks for more than the backend's default page of matches, for a host
 * that narrows them further on its side (the app's build page keeps only the
 * mains of the champion on screen).
 */
export function useTruemainSearch(term: MaybeRefOrGetter<string>, options: { limit?: number } = {}) {
  const apiFetch = useApiFetch()
  const latest = useLatestRequest()
  const results = ref<SearchResultReadModel[]>([])
  // Known players the same term names, answered by the same request.
  const players = ref<SearchPlayerReadModel[]>([])
  const status = ref<SearchStatus>('idle')
  const error = ref<unknown>(null)

  const normalized = computed(() => toValue(term).trim())

  // The backend only searches the game-name part — the bit before '#' — so the
  // "too short" guard must measure that, not the whole Name#TAG string.
  // Otherwise "a#NA1" (5 chars) slips past, fires a request the backend answers
  // empty, and the user sees "no match" instead of the "keep typing" hint.
  const namePart = computed(() => searchNamePart(normalized.value))
  const tooShort = computed(() => isQueryTooShort(normalized.value))

  async function search(query: string) {
    const outcome = await latest.run(signal => apiFetch<SearchResponse>('/truemains/search', {
      query: options.limit ? { q: query, limit: options.limit } : { q: query },
      signal,
    }))
    if (!outcome.latest) return
    if (outcome.ok) {
      results.value = outcome.value.results
      players.value = outcome.value.players ?? []
      error.value = null
      status.value = 'success'
      return
    }
    // Logged as well as surfaced, so prod network/parse errors aren't lost in a silent catch.
    console.error('[truemain-search] request failed', outcome.error)
    results.value = []
    players.value = []
    error.value = outcome.error
    status.value = 'error'
  }

  // Stopped with the scope, so a search the modal closed on never fires.
  const debounced = useTimeoutFn((query: string) => void search(query), SEARCH_DEBOUNCE_MS, { immediate: false })

  watch(normalized, (value) => {
    // Abort what is in flight, not only ignore its answer, so fast typing on a
    // slow link doesn't pile up concurrent requests.
    latest.cancel()
    debounced.stop()

    if (namePart.value.length < SEARCH_MIN_LENGTH) {
      results.value = []
      players.value = []
      error.value = null
      status.value = 'idle'
      return
    }

    // Go pending from the keystroke, not just when the fetch fires: during the
    // debounce window the previous query's results are still on screen, and
    // marking them stale here is what lets the UI gate actions (e.g. Enter)
    // until the current query settles instead of acting on the old top hit.
    status.value = 'pending'

    // Send the full term (tag included) — the gate is on the name part, but
    // the backend still uses the tag to narrow.
    debounced.start(value)
  })

  return { results, players, status, error, tooShort }
}
