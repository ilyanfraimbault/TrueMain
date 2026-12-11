import type { CompositionBuildGamesResponse, CompositionBuildRequest } from '#shared/contract/api'

/**
 * Imperative client for `POST /champions/{id}/composition-build/games`
 * (#940) — the provenance listing behind the confidence strip's "games used"
 * stat. Same shape as {@link useCompositionBuild}: only the latest request may
 * land (`useLatestRead`), so a stale page load from a since-changed draft can
 * never overwrite a fresher one.
 *
 * Kept separate from the recommendation composable on purpose — the drawer
 * fetches only when opened, on its own page, and must never fire on every
 * draft-edit debounce the way the recommendation does.
 */
export function useCompositionBuildGames() {
  const apiFetch = useApiFetch()
  const { data, pending: isLoading, error, run: fetchPage, clear } = useLatestRead(
    (signal, championId: number, body: CompositionBuildRequest, page: number, pageSize?: number) =>
      apiFetch<CompositionBuildGamesResponse>(`/champions/${championId}/composition-build/games`, {
        method: 'POST',
        body,
        query: { page, ...(pageSize ? { pageSize } : {}) },
        signal,
      }),
  )
  return { data, isLoading, error, fetchPage, clear }
}
