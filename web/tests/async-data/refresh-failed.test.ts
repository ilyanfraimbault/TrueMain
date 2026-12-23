import { describe, expect, it, vi } from 'vitest'
import { refreshFailed } from '#common/utils/async-data'

describe('refreshFailed', () => {
  it('re-runs only the sources that failed', async () => {
    const failed = vi.fn(() => Promise.resolve('again'))
    const answered = vi.fn(() => Promise.resolve('fine'))

    const results = await refreshFailed([
      { error: new Error('502'), refresh: failed },
      { error: null, refresh: answered },
      { error: undefined, refresh: answered },
    ])

    expect(failed).toHaveBeenCalledOnce()
    expect(answered).not.toHaveBeenCalled()
    expect(results).toEqual(['again'])
  })

  it('does nothing when nothing failed', async () => {
    await expect(refreshFailed([])).resolves.toEqual([])
  })
})
