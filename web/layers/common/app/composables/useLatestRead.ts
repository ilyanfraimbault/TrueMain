/**
 * "Latest request wins" for the hand-rolled fetchers: each `run`
 * aborts the request still in flight, and an answer is only handed back while no
 * newer `run` (nor `cancel`, nor the scope's disposal) came after it — `$fetch`
 * resolutions are not ordered, so a slow older answer would otherwise land under
 * newer inputs. The token decides which answer may be *written*; the abort
 * decides which request is still worth *fetching*.
 *
 * Disposing the scope cancels: leaving the page stops whatever is in flight, and
 * the aborted request's rejection is a stale one, so it never reaches an `error`.
 * `cancelOnDispose: false` is for an answer written to state that outlives the
 * scope (`useState`): it still lands once the caller is gone.
 */
export function useLatestRequest(options: { cancelOnDispose?: boolean } = {}) {
  let seq = 0
  let controller: AbortController | null = null

  function cancel() {
    seq++
    controller?.abort()
    controller = null
  }

  /**
   * Runs `request`, superseding the previous one. Resolves `{ latest: false }` once
   * superseded, whether it answered or failed; otherwise the answer or the failure.
   */
  async function run<T>(request: (signal: AbortSignal) => Promise<T>): Promise<
    { latest: true, ok: true, value: T } | { latest: true, ok: false, error: unknown } | { latest: false }
  > {
    cancel()
    const token = seq
    controller = new AbortController()
    try {
      const value = await request(controller.signal)
      return token === seq ? { latest: true, ok: true, value } : { latest: false }
    }
    catch (error: unknown) {
      return token === seq ? { latest: true, ok: false, error } : { latest: false }
    }
  }

  if (options.cancelOnDispose !== false) onScopeDispose(cancel)

  return { run, cancel }
}

/**
 * A command-shaped read — re-fired on every edit rather than cached by key, which
 * is what keeps it out of `useAsyncData`'s shared payload — with the latest-wins
 * rules of {@link useLatestRequest}: `run(...args)` fetches, `data` keeps the
 * previous answer until the next lands, a failure clears it and fills `error`,
 * `cancel()` drops whatever is in flight or waiting and keeps the answer,
 * `clear()` drops the answer and the error too.
 *
 * `debounce` (ms) holds each `run` until the calls stop for that long, for a read
 * fired by keystrokes; the request itself still supersedes the one in flight. As
 * a function it is asked each `run`'s wait from its arguments, 0 reading at once.
 * `keepOnError` leaves the previous answer on screen beside the failure, for a
 * panel that would rather show a slightly stale answer than none.
 * `cancelOnDispose: false` lets the read in flight land once the scope is gone,
 * as on {@link useLatestRequest}, for a caller that copies `data` into state
 * outliving it.
 */
export function useLatestRead<A extends unknown[], T>(
  read: (signal: AbortSignal, ...args: A) => Promise<T>,
  options: { debounce?: number | ((...args: A) => number), keepOnError?: boolean, cancelOnDispose?: boolean } = {},
) {
  const data = shallowRef<T | null>(null)
  const pending = ref(false)
  const error = ref<unknown>(null)
  const latest = useLatestRequest({ cancelOnDispose: options.cancelOnDispose })
  let timer: ReturnType<typeof setTimeout> | undefined

  async function fetchNow(args: A) {
    pending.value = true
    error.value = null
    const outcome = await latest.run(signal => read(signal, ...args))
    if (!outcome.latest) return
    if (outcome.ok) data.value = outcome.value
    else {
      error.value = outcome.error
      if (!options.keepOnError) data.value = null
    }
    pending.value = false
  }

  function run(...args: A): Promise<void> {
    clearTimeout(timer)
    const wait = typeof options.debounce === 'function' ? options.debounce(...args) : options.debounce
    if (!wait) return fetchNow(args)
    return new Promise((resolve) => {
      timer = setTimeout(() => resolve(fetchNow(args)), wait)
    })
  }

  function cancel() {
    clearTimeout(timer)
    latest.cancel()
    pending.value = false
  }

  function clear() {
    cancel()
    data.value = null
    error.value = null
  }

  onScopeDispose(() => clearTimeout(timer))

  return { data, pending, error, run, cancel, clear }
}
