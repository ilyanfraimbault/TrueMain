import type { GetPath, GetResponse, PathParamsOf } from '#shared/contract/routes'
import { fillPath } from '#shared/contract/routes'

/**
 * A query as the reads build it: an empty value (`null`, `undefined`, `''`) is left
 * off the wire. Any object, so a typed filter (`ChampionSliceFilters`) passes as is.
 */
export type ApiQuery = object

/** A GET on a contract path: its `{name}` segments, its query, its abort signal. */
export interface ApiGetOptions<P extends GetPath> {
  params?: PathParamsOf<P, 'get'>
  query?: ApiQuery
  signal?: AbortSignal
  /** An HTTP error status resolves `null` instead of throwing, as on both hosts' `useApiFetch`. */
  ignoreResponseError?: boolean
}

/** `query` without its empty values: an unset filter is no parameter, not a blank one. */
export function compactQuery(query: ApiQuery | undefined): Record<string, string | number | boolean> | undefined {
  if (!query) return undefined
  const compact: Record<string, string | number | boolean> = {}
  for (const [name, value] of Object.entries(query) as [string, string | number | boolean | null | undefined][]) {
    if (value !== null && value !== undefined && value !== '') compact[name] = value
  }
  return compact
}

/**
 * The host's `useApiFetch()`, typed by the generated contract: a GET names its
 * path as the API documents it (`/champions/{championId}/matchups`), and the
 * answer is typed from that path rather than restated at every call site.
 *
 * The path is filled here, so the host fetcher still receives a plain path and
 * its own signature: the site's and the desktop app's `useApiFetch` stay as they
 * are (`README.md`, "What each app provides"). Call it in setup, like
 * `useApiFetch`.
 */
export function useApiGet() {
  const apiFetch = useApiFetch()
  return <P extends GetPath>(path: P, options: ApiGetOptions<P> = {}): Promise<GetResponse<P>> =>
    apiFetch<GetResponse<P>>(fillPath(path, options.params as Record<string, string | number> | undefined), {
      query: compactQuery(options.query),
      signal: options.signal,
      ignoreResponseError: options.ignoreResponseError,
    })
}
