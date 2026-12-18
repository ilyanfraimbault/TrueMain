import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope, onScopeDispose, ref, shallowRef } from 'vue'

/**
 * Latest request wins: an answer is handed back only while no newer request,
 * `cancel` or disposal of the scope came after it.
 */

beforeEach(() => {
  vi.resetModules()
  vi.stubGlobal('onScopeDispose', onScopeDispose)
  vi.stubGlobal('ref', ref)
  vi.stubGlobal('shallowRef', shallowRef)
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

function held<T>() {
  let resolve: (value: T) => void = () => {}
  let reject: (error: unknown) => void = () => {}
  const promise = new Promise<T>((ok, fail) => {
    resolve = ok
    reject = fail
  })
  return { promise, resolve, reject }
}

describe('useLatestRequest', () => {
  it('hands back the newest answer and marks an older one landing last as stale', async () => {
    const { useLatestRequest } = await import('#common/composables/useLatestRead')
    const latest = effectScope().run(() => useLatestRequest())!
    const first = held<string>()
    const second = held<string>()

    const older = latest.run(() => first.promise)
    const newer = latest.run(() => second.promise)
    second.resolve('newer')
    first.resolve('older')

    expect(await newer).toEqual({ latest: true, ok: true, value: 'newer' })
    expect(await older).toEqual({ latest: false })
  })

  it('aborts the superseded request and keeps its failure from surfacing', async () => {
    const { useLatestRequest } = await import('#common/composables/useLatestRead')
    const latest = effectScope().run(() => useLatestRequest())!
    let signal: AbortSignal | undefined

    const older = latest.run(async (given) => {
      signal = given
      throw new Error('aborted')
    })
    latest.cancel()

    expect(signal?.aborted).toBe(true)
    expect(await older).toEqual({ latest: false })
  })

  it('returns the newest failure as one', async () => {
    const { useLatestRequest } = await import('#common/composables/useLatestRead')
    const latest = effectScope().run(() => useLatestRequest())!
    const error = new Error('offline')

    expect(await latest.run(() => Promise.reject(error))).toEqual({ latest: true, ok: false, error })
  })

  it('drops the answer still out when its scope is disposed', async () => {
    const { useLatestRequest } = await import('#common/composables/useLatestRead')
    const scope = effectScope()
    const latest = scope.run(() => useLatestRequest())!
    const answer = held<string>()

    const outcome = latest.run(() => answer.promise)
    scope.stop()
    answer.resolve('late')

    expect(await outcome).toEqual({ latest: false })
  })

  it('keeps it with cancelOnDispose off, for state that outlives the scope', async () => {
    const { useLatestRequest } = await import('#common/composables/useLatestRead')
    const scope = effectScope()
    const latest = scope.run(() => useLatestRequest({ cancelOnDispose: false }))!
    const answer = held<string>()

    const outcome = latest.run(() => answer.promise)
    scope.stop()
    answer.resolve('late')

    expect(await outcome).toEqual({ latest: true, ok: true, value: 'late' })
  })
})

describe('useLatestRead', () => {
  it('keeps the newest answer, clears it on failure, and drops everything on clear', async () => {
    const { useLatestRead } = await import('#common/composables/useLatestRead')
    const read = vi.fn<(signal: AbortSignal, id: number) => Promise<string>>()
    const { data, pending, error, run, clear } = effectScope().run(() => useLatestRead(read))!
    const first = held<string>()
    read.mockReturnValueOnce(first.promise).mockResolvedValueOnce('two')

    const older = run(1)
    expect(pending.value).toBe(true)
    await run(2)
    first.resolve('one')
    await older
    expect(data.value).toBe('two')
    expect(pending.value).toBe(false)

    read.mockRejectedValueOnce(new Error('offline'))
    await run(3)
    expect(data.value).toBeNull()
    expect(error.value).toEqual(new Error('offline'))

    clear()
    expect(error.value).toBeNull()
    expect(read).toHaveBeenLastCalledWith(expect.any(AbortSignal), 3)
  })

  it('waits for the calls to stop before reading, with a debounce', async () => {
    vi.useFakeTimers()
    const { useLatestRead } = await import('#common/composables/useLatestRead')
    const read = vi.fn(async (_signal: AbortSignal, query: string) => query.toUpperCase())
    const { data, run } = effectScope().run(() => useLatestRead(read, { debounce: 200 }))!

    void run('a')
    const last = run('ab')
    await vi.advanceTimersByTimeAsync(200)
    await last

    expect(read).toHaveBeenCalledTimes(1)
    expect(data.value).toBe('AB')
  })

  it('keeps the previous answer beside a failure with keepOnError', async () => {
    const { useLatestRead } = await import('#common/composables/useLatestRead')
    const read = vi.fn<(signal: AbortSignal) => Promise<string>>()
      .mockResolvedValueOnce('first')
      .mockRejectedValueOnce(new Error('offline'))
    const { data, error, run } = effectScope().run(() => useLatestRead(read, { keepOnError: true }))!

    await run()
    await run()

    expect(data.value).toBe('first')
    expect(error.value).toEqual(new Error('offline'))
  })

  it('asks each run its wait when the debounce is a function, 0 reading at once', async () => {
    vi.useFakeTimers()
    const { useLatestRead } = await import('#common/composables/useLatestRead')
    const read = vi.fn(async (_signal: AbortSignal, wait: number) => wait)
    const { data, run } = effectScope().run(() => useLatestRead(read, { debounce: wait => wait }))!

    await run(0)
    expect(data.value).toBe(0)

    void run(300)
    await vi.advanceTimersByTimeAsync(299)
    expect(read).toHaveBeenCalledTimes(1)
    await vi.advanceTimersByTimeAsync(1)
    expect(data.value).toBe(300)
  })

  it('cancels what is waiting or in flight and keeps the answer', async () => {
    vi.useFakeTimers()
    const { useLatestRead } = await import('#common/composables/useLatestRead')
    const signals: AbortSignal[] = []
    const answer = held<string>()
    const read = vi.fn((signal: AbortSignal, query: string) => {
      signals.push(signal)
      return query === 'slow' ? answer.promise : Promise.resolve(query)
    })
    const { data, pending, run, cancel } = effectScope().run(() => useLatestRead(read, { debounce: 100 }))!

    void run('kept')
    await vi.advanceTimersByTimeAsync(100)
    void run('slow')
    await vi.advanceTimersByTimeAsync(100)
    expect(pending.value).toBe(true)

    void run('never')
    cancel()
    answer.resolve('late')
    await vi.advanceTimersByTimeAsync(100)

    expect(signals[1]?.aborted).toBe(true)
    expect(read).toHaveBeenCalledTimes(2)
    expect(data.value).toBe('kept')
    expect(pending.value).toBe(false)
  })

  it('drops the read in flight with its scope, unless cancelOnDispose is off', async () => {
    const { useLatestRead } = await import('#common/composables/useLatestRead')
    const dropped = held<string>()
    const kept = held<string>()
    const disposed = effectScope()
    const outlived = effectScope()
    const first = disposed.run(() => useLatestRead(() => dropped.promise))!
    const second = outlived.run(() => useLatestRead(() => kept.promise, { cancelOnDispose: false }))!

    const runs = [first.run(), second.run()]
    disposed.stop()
    outlived.stop()
    dropped.resolve('late')
    kept.resolve('late')
    await Promise.all(runs)

    expect(first.data.value).toBeNull()
    expect(second.data.value).toBe('late')
  })
})
