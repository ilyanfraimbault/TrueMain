import type { MaybeRefOrGetter } from 'vue'
import type { BodyOf, GetPath, GetQuery, GetResponse, Method, PathOf, PathParamsOf, QueryOf, ResponseOf } from '#site-shared/contract/routes'
import { fillPath } from '#site-shared/contract/routes'

// The ops-API client: `useOps(path, query)` for a watched read — called with its path
// where the read is used, no per-route wrapper — and `opsCall` for a one-off request.
// The named one-off calls and writes live next to it, one file per area:
// `useOpsAccounts.ts`, `useOpsAudit.ts`, `useOpsDataQuality.ts`, `useOpsPersonas.ts`.

/** An ops route as the browser asks for it, under `/api/ops` (backend `/ops/...`). */
export type OpsPath = GetPath extends infer P ? P extends `/ops${infer Rest}` ? Rest : never : never

/** What a `GET` on the ops route `P` answers with. */
export type OpsResponse<P extends OpsPath> = GetResponse<`/ops${P}`>

/** The query a `GET` on the ops route `P` accepts. */
export type OpsQueryOf<P extends OpsPath> = GetQuery<`/ops${P}`>

type LooseQuery = Record<string, string | number | boolean | undefined | null>

export type OpsQuery = Record<string, string | number | boolean>

/**
 * Thin wrapper around `useFetch('/api/ops' + path)` — the browser-facing,
 * session-authenticated proxy to the backend ops API. Returns the `useFetch`
 * shape (`data`, `pending`, `error`, `refresh`, `status`) plus `refreshing`.
 *
 * The path is checked against the API's contract (`#site-shared/contract`), which
 * also types the query and the payload.
 *
 * Stale-while-revalidate across navigations, on Nuxt's own data cache: each read is
 * keyed by (path, query), and the payload Nuxt keeps under that key
 * (`nuxtApp.payload.data`, retained after unmount by `experimental.purgeCachedData:
 * false`) is the read's `default`. A panel returning to a key draws it at once while
 * the request runs, and a failed request falls back to it (Nuxt resets a failed
 * fetch's `data` to `default()`). Hence the one departure from `useFetch`:
 * **`pending` means "nothing to draw yet"** — a request in flight with no payload
 * on screen, the skeleton's condition — while `refreshing` is any request in
 * flight, what a refresh button's spinner shows.
 *
 * `lastGood` is `data` as a panel that must never blank draws it: `null` when nothing
 * was ever measured for this key, never another key's payload once a request for this
 * one has settled.
 *
 * `query` may be a getter/ref so callers can pass reactive filters; `useFetch`
 * watches it and re-fetches when it changes. No per-request `server` option: the
 * whole app is `ssr: false` (`nuxt.config.ts`), so every ops fetch runs client-side.
 */
export function useOps<P extends OpsPath>(path: P, query?: MaybeRefOrGetter<OpsQueryOf<P>>) {
  return opsFetch<OpsResponse<P>>(path, query)
}

/** An ops route served on method `M`, as the browser asks for it under `/api/ops`. */
export type OpsRoute<M extends Method> = PathOf<M> extends infer P ? P extends `/ops${infer Rest}` ? Rest : never : never

type Backend<P extends string, M extends Method> = Extract<`/ops${P}`, PathOf<M>>

/** What a one-off ops call takes: the route's `{name}` values, its query and its body, all from the contract. */
export interface OpsCallOptions<P extends OpsRoute<M>, M extends Method> {
  path?: PathParamsOf<Backend<P, M>, M>
  query?: QueryOf<Backend<P, M>, M>
  body?: BodyOf<Backend<P, M>, M>
}

/**
 * A one-off ops request (`$fetch`): a write, or a read the caller fires imperatively (a
 * slide-over's detail, a poll) rather than watching a key. Throws a `FetchError` on any
 * non-2xx, which the caller catches.
 */
export function opsCall<M extends Method, const P extends OpsRoute<M>>(
  method: M,
  path: P,
  options: OpsCallOptions<P, M> = {},
): Promise<ResponseOf<Backend<P, M>, M>> {
  return $fetch(`/api/ops${fillPath(path, options.path as Record<string, string | number> | undefined)}`, {
    method: method.toUpperCase() as Uppercase<M>,
    query: options.query as Record<string, unknown> | undefined,
    body: options.body as Record<string, unknown> | undefined,
  }) as Promise<ResponseOf<Backend<P, M>, M>>
}

/**
 * Strip `undefined`, `null`, and empty-string values from a query object so an unset
 * filter is omitted from the request entirely (the backend treats an absent param as
 * "no filter"). Numbers — including `0` — are preserved.
 */
export function cleanQuery(filters: LooseQuery): OpsQuery {
  const out: OpsQuery = {}
  for (const [key, value] of Object.entries(filters)) {
    if (value === undefined || value === null || value === '') {
      continue
    }
    out[key] = value
  }
  return out
}

/**
 * The data key of one ops read. Distinct per (path, query) so concurrent panels
 * hitting the same path with different filters never share an entry: the Overview's
 * unfiltered `/stats/champions` and the Champions panel's region-filtered one would
 * otherwise clobber each other's data.
 */
export function opsDataKey(path: string, query?: OpsQuery): string {
  return query ? `ops:${path}:${JSON.stringify(query)}` : `ops:${path}`
}

function opsFetch<T>(path: string, query?: MaybeRefOrGetter<LooseQuery>) {
  const queryParams = query
    ? computed(() => cleanQuery(toValue(query)))
    : undefined
  const key = queryParams
    ? computed(() => opsDataKey(path, queryParams.value))
    : opsDataKey(path)
  const nuxtApp = useNuxtApp()
  const fetched = useFetch<T>(`/api/ops${path}`, {
    query: queryParams,
    key,
    // Cast: a typed `default` would widen `data` past `T | undefined`, and
    // `useFetch`'s overloads resolve its data type through conditional types a
    // generic `T` cannot satisfy.
    default: (() => nuxtApp.payload.data[toValue(key)]) as () => undefined,
    // Two panels mounting one key share the request in flight instead of
    // cancelling it; an explicit refresh still sends its own (below).
    dedupe: 'defer',
  })
  // A refresh button or a live tick asks for figures newer than any request already
  // in flight, so it replaces that request rather than joining it.
  const refresh: typeof fetched.refresh = options => fetched.refresh({ dedupe: 'cancel', ...options })

  const refreshing = computed(() => fetched.status.value === 'pending')
  const pending = computed(() =>
    refreshing.value && (fetched.data.value === undefined || fetched.data.value === null),
  )
  const lastGood = computed(() => (fetched.data.value ?? null) as T | null)
  return { ...fetched, refresh, execute: refresh, pending, refreshing, lastGood }
}
