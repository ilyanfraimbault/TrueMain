import type { CompositionBuildRequest, CompositionBuildResponse } from '#shared/contract/api'

/**
 * Imperative client for `POST /champions/{id}/composition-build`. Hand-rolled
 * refs instead of `useAsyncData` — the recommendation is a command re-fired on
 * every draft edit, not a cache-keyed read (the 30s response cache lives
 * server-side, keyed on the normalised draft).
 *
 * Tuned for the live-updating builder: `data` survives the next request rather
 * than being cleared on submit, so a consumer can choose to keep rendering it
 * (the matchup page no longer does — it shows skeletons while `isLoading`), and
 * only the latest request may land (`useLatestRead`), so a slow older query can
 * never overwrite a newer draft's result, and a burst of draft edits no longer
 * leaves every older request running to completion (#1712).
 */
export function useCompositionBuild() {
  const apiFetch = useApiFetch()
  const { data, pending: isLoading, error, run: submit, clear } = useLatestRead(
    (signal, championId: number, body: CompositionBuildRequest) => apiFetch<CompositionBuildResponse>(
      `/champions/${championId}/composition-build`,
      { method: 'POST', body, signal },
    ),
  )
  return { data, isLoading, error, submit, clear }
}
