/**
 * True while a `useAsyncData` source hasn't produced data yet. `idle` is the
 * pre-fetch state from `useLazy*` before the client kicks off the request —
 * treat it as loading too, otherwise the SSR shell briefly renders the empty
 * state before the first fetch starts.
 */
export function isLoadingStatus(status: 'idle' | 'pending' | 'success' | 'error'): boolean {
  return status === 'idle' || status === 'pending'
}

/** One fetch a page can re-run: its current error and the call that re-runs it. */
export interface RetryableSource {
  error: unknown
  refresh: () => Promise<unknown>
}

/**
 * Re-runs only the sources that failed, together. A page whose alert merges
 * several fetches retries what broke, not what already answered. One pass, no
 * loop: a failure the API caches for a while answers the same error again.
 */
export function refreshFailed(sources: readonly RetryableSource[]): Promise<unknown[]> {
  return Promise.all(sources.filter(source => source.error != null).map(source => source.refresh()))
}
