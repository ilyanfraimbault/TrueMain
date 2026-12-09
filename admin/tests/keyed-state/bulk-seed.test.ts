import { flushPromises } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, effectScope, nextTick, ref, watch } from 'vue'
import { useBulkSeed } from '~/composables/useBulkSeed'
import { BULK_PREVIEW_LIMIT, BULK_SEED_CAP, rowsToSeed, seedButtonLabel } from '~/utils/seed-bulk'

// "Seed all" spends Riot budget per row, so it has brakes (#2728): a cap per run, a
// second click above a threshold, and a Stop that ends the pulling.

function lines(n: number): string {
  return Array.from({ length: n }, (_, i) => `Player${i}#TAG`).join('\n')
}

describe('bulk seed helpers', () => {
  it('leaves out the rows the backend took, and retries the failed ones', () => {
    const rows = [{ key: 'a' }, { key: 'b' }, { key: 'c' }, { key: 'd' }]
    const outcomes = { a: { outcome: 'ok' as const }, b: { outcome: 'duplicate' as const }, c: { outcome: 'failed' as const } }
    expect(rowsToSeed(rows, outcomes).map(r => r.key)).toEqual(['c', 'd'])
  })

  it('names the batch, what is left after it, and the confirmation', () => {
    expect(seedButtonLabel({ batch: 3, remaining: 3, armed: false })).toBe('Seed all (3)')
    expect(seedButtonLabel({ batch: 200, remaining: 1500, armed: false })).toBe('Seed 200 of 1,500')
    expect(seedButtonLabel({ batch: 200, remaining: 1500, armed: true })).toBe('Confirm: seed 200')
  })
})

describe('useBulkSeed', () => {
  let pending: Array<() => void>
  let calls: number

  beforeEach(() => {
    pending = []
    calls = 0
    vi.stubGlobal('ref', ref)
    vi.stubGlobal('computed', computed)
    vi.stubGlobal('watch', watch)
    vi.stubGlobal('useActionToast', () => ({ success: vi.fn(), warning: vi.fn() }))
    vi.stubGlobal('extractFetchError', () => 'error')
    vi.stubGlobal('seedAccount', () => {
      calls++
      return new Promise((resolve) => {
        pending.push(() => resolve({ created: true, status: 'Pending' }))
      })
    })
  })
  afterEach(() => vi.unstubAllGlobals())

  function setup(n: number) {
    const scope = effectScope()
    const seed = scope.run(() => useBulkSeed(() => {}))!
    seed.raw.value = lines(n)
    return seed
  }

  async function settleAll() {
    while (pending.length > 0) {
      pending.shift()!()
      await flushPromises()
    }
  }

  it('sends a small list on the first click', async () => {
    const seed = setup(3)
    await nextTick()
    const run = seed.seedAll()
    expect(seed.running.value).toBe(true)
    await settleAll()
    await run
    expect(calls).toBe(3)
    expect(seed.summaryTitle.value).toBe('All rows queued')
  })

  it('asks for a second click on a large list, and caps the run', async () => {
    const seed = setup(BULK_SEED_CAP + 50)
    await nextTick()
    expect(seed.seedLabel.value).toBe(`Seed ${BULK_SEED_CAP} of ${BULK_SEED_CAP + 50}`)
    await seed.seedAll()
    expect(calls).toBe(0)
    expect(seed.seedLabel.value).toBe(`Confirm: seed ${BULK_SEED_CAP}`)

    const run = seed.seedAll()
    await settleAll()
    await run
    expect(calls).toBe(BULK_SEED_CAP)
    expect(seed.remainingRows.value).toHaveLength(50)
    expect(seed.seedLabel.value).toBe('Seed all (50)')
  })

  it('stops pulling rows on Stop, lets the requests in flight finish, and keeps the rest pending', async () => {
    const seed = setup(30)
    await nextTick()
    await seed.seedAll()
    const run = seed.seedAll()
    await flushPromises()
    expect(calls).toBe(3)

    seed.stop()
    await settleAll()
    await run
    expect(calls).toBe(3)
    expect(seed.running.value).toBe(false)
    expect(seed.summaryTitle.value).toBe('Import stopped')
    expect(seed.summaryDescription.value).toBe('3 queued · 27 not sent')
    expect(seed.remainingRows.value).toHaveLength(27)
    expect(seed.previewRows.value.filter(r => r.outcome === 'queued')).toHaveLength(0)
  })

  it('previews only the first rows of a large paste', async () => {
    const seed = setup(BULK_PREVIEW_LIMIT + 7)
    await nextTick()
    expect(seed.previewRows.value).toHaveLength(BULK_PREVIEW_LIMIT)
    expect(seed.previewOverflow.value).toBe(7)
  })
})
