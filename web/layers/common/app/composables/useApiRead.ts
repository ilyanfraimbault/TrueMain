import type { AsyncData, NuxtError } from '#app'
import type { GetPath, GetResponse, PathParamsOf } from '#shared/contract/routes'
import { fillPath } from '#shared/contract/routes'
import { fetchErrorStatus } from '#common/utils/errors'
import { isLoadingStatus } from '#common/utils/async-data'
import { compactQuery, type ApiQuery } from '#common/composables/useApiGet'

/**
 * What a read asks for: a path, its `{name}` segments, its query. A contract path
 * types its segments and its answer; any other (the site's own `/champion-summary/*`)
 * leaves the answer to the caller.
 */
export interface ApiReadRequest<P extends string> {
  path: P
  params?: P extends GetPath ? PathParamsOf<P, 'get'> : never
  query?: ApiQuery
}

/** The answer of a contract path, `unknown` for any other. */
export type ApiReadResponse<P extends string> = P extends GetPath ? GetResponse<P> : unknown

export interface ApiReadOptions<T> {
  /**
   * The read's cache key. Keys are what SSR payload reuse and every other call
   * of the same read share an entry by, so a read keeps the key it had (#1619):
   * `apiReadKey` builds the usual shapes.
   */
  key: () => string
  /**
   * Holds the request while false, for an input the key does not carry (the
   * champion's resolved lane). Watched, so opening it fetches; while it is shut
   * the read resolves `default` and the returned `pending` stays true — a shut
   * gate is a wait, not an answer (#1234).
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
  /** Run during SSR, so the answer rides the payload. Off by default: most reads are client-only (#149). */
  server?: boolean
  /** Lazy (the default), or `false` for a read a page awaits (#1689). */
  lazy?: boolean
}

/** What `useApiRead` returns: the `useAsyncData` result, awaitable. */
export type ApiRead<T> = AsyncData<T | null, NuxtError | undefined>

/**
 * A keyed backend read: one `useAsyncData` entry per key, refetched when the key
 * changes (the key carries every input the request does, so no watch list
 * restates them), its request cancelled when superseded (#1712). `request`
 * returns null while there is nothing to ask yet — no lane, no account typed —
 * and the read resolves `default` without a round trip.
 *
 * Its path is filled here, so it runs on either app's `useApiFetch`.
 */
export function useApiRead<P extends string, T = ApiReadResponse<P>>(
  request: () => ApiReadRequest<P> | null,
  options: ApiReadOptions<NoInfer<T>>,
): ApiRead<T> {
  const apiFetch = useApiFetch()
  const gate = computed(() => toValue(options.gate ?? true))
  const fallback = (): T | null => options.default?.() ?? null

  const read = useAsyncData<T | null>(
    options.key,
    async (_nuxtApp, { signal }) => {
      const target = gate.value ? request() : null
      if (!target) return fallback()
      try {
        const answer = await apiFetch<T>(fillPath(target.path, target.params as Record<string, string | number> | undefined), { query: compactQuery(target.query), signal })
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
      watch: options.gate === undefined ? undefined : [gate],
    },
  )

  if (options.gate === undefined) return read
  // Nuxt's own `pending` only knows about the request; a shut gate is pending too.
  return Object.assign(read, { pending: computed(() => !gate.value || isLoadingStatus(read.status.value)) })
}

/** The usual key shape: the read's name and its inputs, an unset one as an empty segment. */
export function apiReadKey(name: string, parts: readonly (string | number | null | undefined)[], separator = '-'): string {
  return [name, ...parts.map(part => part ?? '')].join(separator)
}

/** A key that is the read's name and its whole query (`champion-directory-pageSize=50&patch=16.1`). */
export function apiQueryKey(name: string, query: Record<string, string | number>): string {
  return `${name}-${Object.entries(query).map(([key, value]) => `${key}=${value}`).join('&')}`
}
