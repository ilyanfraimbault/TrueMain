/**
 * "Latest request wins" for the hand-rolled fetchers (#1234, #1712): each `run`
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
 * `clear()` drops both and whatever is in flight.
 *
 * `debounce` (ms) holds each `run` until the calls stop for that long, for a read
 * fired by keystrokes; the request itself still supersedes the one in flight.
 */
export function useLatestRead<A extends unknown[], T>(
  read: (signal: AbortSignal, ...args: A) => Promise<T>,
  options: { debounce?: number } = {},
) {
  const data = shallowRef<T | null>(null)
  const pending = ref(false)
  const error = ref<unknown>(null)
  const latest = useLatestRequest()
  let timer: ReturnType<typeof setTimeout> | undefined

  async function fetchNow(args: A) {
    pending.value = true
    error.value = null
    const outcome = await latest.run(signal => read(signal, ...args))
    if (!outcome.latest) return
    if (outcome.ok) data.value = outcome.value
    else {
      error.value = outcome.error
      data.value = null
    }
    pending.value = false
  }

  function run(...args: A): Promise<void> {
    if (!options.debounce) return fetchNow(args)
    clearTimeout(timer)
    return new Promise((resolve) => {
      timer = setTimeout(() => resolve(fetchNow(args)), options.debounce)
    })
  }

  function clear() {
    clearTimeout(timer)
    latest.cancel()
    data.value = null
    error.value = null
    pending.value = false
  }

  onScopeDispose(() => clearTimeout(timer))

  return { data, pending, error, run, clear }
}
