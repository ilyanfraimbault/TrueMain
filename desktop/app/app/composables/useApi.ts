/**
 * One way to ask TrueMain for something, whichever host the app runs in.
 *
 * Inside Tauri a read goes through Rust — `api.rs` says why: the webview would
 * meet CORS against an origin the site never expected, and the CSP would have
 * to open to a remote host. In `npm run dev` there is no Rust, and the dev
 * server proxies `/api` to the site's public entry point instead (nuxt.config).
 */
import { answerStaticEndpoint } from '~/utils/static-endpoints'
import { shell } from '~/utils/shell'
import { asFetchError, isMaintenance } from '~/utils/shell-error'

type QueryValue = string | number | boolean | null | undefined
/** A list repeats its key, one pair per entry (`?player=a&player=b`). */
type Query = Record<string, QueryValue | readonly QueryValue[]>

/** The query as `[key, value]` pairs, empty values left out rather than sent blank. */
function pairs(query: Query): [string, string][] {
  return Object.entries(query)
    .flatMap(([key, value]) => (Array.isArray(value) ? value : [value]).map(entry => [key, entry] as const))
    .filter(([, value]) => value !== null && value !== undefined && value !== '')
    .map(([key, value]) => [key, String(value)])
}

/** How a read is sent: whether the window's loading bar ignores it, and what may replace it. */
export interface ReadOptions {
  /**
   * A read no click asked for — the in-game next item, re-asked as the game
   * moves. Every other read runs the loading bar while it is out.
   */
  background?: boolean
  /**
   * A key a newer request under the same key replaces this one by, inside the
   * app: the shell aborts this one and it rejects as superseded
   * (`isSuperseded`) — champion select moves faster than the API answers.
   */
  replaces?: string
  /**
   * Gives the read up: it rejects with the signal's reason, and an aborted
   * signal keeps it from reaching the shell at all. The shell cannot stop a
   * read already sent (only `replaces` does), so its answer is dropped instead.
   */
  signal?: AbortSignal
  /**
   * Fails at once while TrueMain is being updated instead of waiting for it,
   * for a caller that has another source to show meanwhile (the client).
   */
  failWhileUpdating?: boolean
}

/** `work`, or the signal's reason as soon as it aborts. */
function abortable<T>(work: Promise<T>, signal: AbortSignal | undefined): Promise<T> {
  if (!signal) return work
  return new Promise<T>((resolve, reject) => {
    const abort = () => reject(signal.reason)
    signal.addEventListener('abort', abort, { once: true })
    work.then(resolve, reject).finally(() => signal.removeEventListener('abort', abort))
  })
}

/**
 * `send`'s answer, asked again once TrueMain is back when it is being updated:
 * a page opened meanwhile keeps its skeleton under the maintenance notice
 * (`AppMaintenanceNotice`) and fills in by itself, instead of failing.
 */
async function throughMaintenance(send: () => Promise<unknown>, { signal, failWhileUpdating }: ReadOptions): Promise<unknown> {
  for (;;) {
    try {
      return await send()
    }
    catch (error) {
      if (!isMaintenance(error) || signal?.aborted) throw error
      const back = untilBack()
      if (failWhileUpdating) throw error
      await back
    }
    signal?.throwIfAborted()
  }
}

/**
 * The shell's answer as the caller's type — it passes the API's JSON through
 * untouched, so its shape is the API's contract — or its refusal as the app's
 * callers read one; counted by the loading bar unless it runs in the background.
 */
function answer<T>(send: () => Promise<unknown>, options: ReadOptions): Promise<T> {
  if (options.signal?.aborted) return Promise.reject(options.signal.reason)
  const work = abortable(throughMaintenance(send, options).then(body => body as T, (error: unknown) => {
    throw asFetchError(error)
  }), options.signal)
  return options.background ? work : trackLoad(work)
}

/**
 * A read-only GET. Inside Tauri only the routes the shell lists are reachable
 * (`src-tauri/api-routes.json`) — it is not a general proxy onto the API.
 */
export function apiGet<T>(path: string, query: Query = {}, options: ReadOptions = {}): Promise<T> {
  return answer<T>(() => shell.apiGet(path, pairs(query)), options)
}

/**
 * A POST read — a read that takes a draft or a game as its body. Inside Tauri
 * only the routes the shell lists are reachable.
 */
export function apiPost<T>(path: string, body: unknown, query: Query = {}, options: ReadOptions = {}): Promise<T> {
  return answer<T>(() => shell.apiPost(path, pairs(query), body, options.replaces ?? null), options)
}

/**
 * Open a page of the site in the player's browser. The app shows what a
 * decision in the next thirty seconds needs; the site is where the rest lives.
 * Which site is the shell's to say (`site.rs`): a preprod build opens preprod.
 */
export async function openOnSite(path: string) {
  await shell.openOnSite(path)
}

/** The options the shared pages pass to their fetcher — the site's `ApiFetchOptions`, as far as the app reads them. */
export interface ApiFetchOptions {
  query?: Query
  method?: 'GET' | 'POST'
  body?: unknown
  /** Gives the read up, as `ReadOptions.signal` does. */
  signal?: AbortSignal
  /** As on the site: an HTTP error status resolves `null` instead of throwing (a 404 read as "not found"). */
  ignoreResponseError?: boolean
}

/**
 * Whether a failed read got an answer from TrueMain — an HTTP error status —
 * rather than none at all. Only the first is what `ignoreResponseError` turns
 * into `null`: an offline app must say it cannot reach TrueMain, not that a
 * player does not exist.
 */
function isResponseError(error: unknown): boolean {
  return typeof (error as { statusCode?: unknown } | null)?.statusCode === 'number'
}

/**
 * The app's answer to the site's `useApiFetch` (`web/app/composables/useApi.ts`),
 * which the shared pages of `web/layers/common` call: a path under `/api` to its
 * parsed body. TrueMain's own reads go through `apiGet` / `apiPost`; the site's
 * `/static/*` lookups are Nitro routes the app does not have, so they are
 * answered here from Data Dragon in the same shapes (`utils/static-endpoints.ts`).
 */
export function useApiFetch() {
  return async <T>(path: string, options: ApiFetchOptions = {}): Promise<T> => {
    const query = options.query ?? {}
    if (options.method !== 'POST') {
      const local = await answerStaticEndpoint(path, query)
      if (local !== undefined) return local as T
    }
    const read = { signal: options.signal }
    try {
      return options.method === 'POST'
        ? await apiPost<T>(path, options.body, query, read)
        : await apiGet<T>(path, query, read)
    }
    catch (error) {
      if (options.ignoreResponseError && isResponseError(error)) return null as T
      throw error
    }
  }
}
