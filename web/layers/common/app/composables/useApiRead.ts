import type { AsyncData, AsyncDataOptions, NuxtError } from '#app'
import { fetchErrorStatus } from '#common/utils/errors'
import { isLoadingStatus } from '#common/utils/async-data'

/** The host's fetcher, as `useApiFetch()` returns it on either app. */
export type ApiFetch = ReturnType<typeof useApiFetch>

export interface ApiReadOptions<T> {
  /**
   * The read's cache key. Keys are what SSR payload reuse and every other call
   * of the same read share an entry by, so a read keeps the key it had:
   * `apiReadKey` builds the usual shapes.
   */
  key: () => string
  /**
   * Holds the request while false, for an input the key does not carry (the
   * champion's resolved lane). Watched, so opening it fetches; while it is shut
   * the read resolves `default` and the returned `pending` stays true — a shut
   * gate is a wait, not an answer.
   */
  gate?: MaybeRefOrGetter<boolean>
  /** The data before the first answer, and what a shut gate or an empty request resolves. Null without it. */
  default?: () => T | null
  /**
   * Failures that mean "nothing here" rather than an error, resolved null: the
   * statuses listed (a 404 for an unknown player), or `'error'` for any failure
   * of a read whose absence is its own answer.
   */
  nullOn?: readonly number[] | 'error'
  /** Whether an answer is usable; one that is not reads as null, like a 404 (a 2xx missing its rows). */
  accept?: (answer: T) => boolean
  /** Run during SSR, so the answer rides the payload. Off by default: most reads are client-only. */
  server?: boolean
  /** Lazy (the default), or `false` for a read a page awaits. */
  lazy?: boolean
  /** Nuxt's own cache lookup, for a read that stashes an answer under another key than the one it asked for. */
  getCachedData?: AsyncDataOptions<T | null>['getCachedData']
}

/** What `useApiRead` returns: the `useAsyncData` result, awaitable. */
export type ApiRead<T> = AsyncData<T | null, NuxtError | undefined>

/**
 * A keyed backend read: one `useAsyncData` entry per key, refetched when the key
 * changes (the key carries every input the request does, so no watch list
 * restates them), its request cancelled when superseded.
 *
 * `fetch` makes the request with the host's fetcher and the signal it is handed,
 * or returns null while there is nothing to ask yet — no lane, no account typed —
 * and the read resolves `default` without a round trip. The request stays a
 * literal-path fetcher call at the call site: the desktop app checks its route
 * table against exactly those (`desktop/app/tests/api-routes.test.ts`).
 */
export function useApiRead<T>(
  fetch: (apiFetch: ApiFetch, signal: AbortSignal) => Promise<T> | null,
  options: ApiReadOptions<NoInfer<T>>,
): ApiRead<T> {
  const fetcher = useApiFetch()
  const gate = computed(() => toValue(options.gate ?? true))
  const fallback = (): T | null => options.default?.() ?? null

  const read = useAsyncData<T | null>(
    options.key,
    async (_nuxtApp, { signal }) => {
      const request = gate.value ? fetch(fetcher, signal) : null
      if (!request) return fallback()
      try {
        const answer = await request
        return !options.accept || options.accept(answer) ? answer : null
      }
      catch (error: unknown) {
        const status = fetchErrorStatus(error)
        if (options.nullOn === 'error' || (status !== undefined && options.nullOn?.includes(status))) return null
        throw error
      }
    },
    {
      lazy: options.lazy ?? true,
      server: options.server ?? false,
      default: options.default,
      getCachedData: options.getCachedData,
      watch: options.gate === undefined ? undefined : [gate],
    },
  ) as ApiRead<T>

  if (options.gate === undefined) return read
  // Nuxt's own `pending` only knows about the request; a shut gate is pending too.
  return Object.assign(read, { pending: computed(() => !gate.value || isLoadingStatus(read.status.value)) })
}

/** A query without its empty values: an unset filter is no parameter, not a blank one. */
export function compactQuery(query: object | undefined): Record<string, string | number | boolean> | undefined {
  if (!query) return undefined
  const compact: Record<string, string | number | boolean> = {}
  for (const [name, value] of Object.entries(query) as [string, string | number | boolean | null | undefined][]) {
    if (value !== null && value !== undefined && value !== '') compact[name] = value
  }
  return compact
}

/** The usual key shape: the read's name and its inputs, an unset one as an empty segment. */
export function apiReadKey(name: string, parts: readonly (string | number | null | undefined)[], separator = '-'): string {
  return [name, ...parts.map(part => part ?? '')].join(separator)
}

/** A key that is the read's name and its whole query (`champion-directory-pageSize=50&patch=16.1`). */
export function apiQueryKey(name: string, query: Record<string, string | number>): string {
  return `${name}-${Object.entries(query).map(([key, value]) => `${key}=${value}`).join('&')}`
}
