import { mockNuxtImport, mountSuspended } from '@nuxt/test-utils/runtime'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import type { SearchResponse } from '#shared/contract/api'
import { SEARCH_DEBOUNCE_MS, useTruemainSearch } from '#common/composables/useTruemainSearch'

// The search box's latest-wins rules: only the newest keystroke's answer is
// written, a term dropped below the floor or a closed palette never fires the
// search still waiting out its debounce, and a failure is surfaced.

const { apiFetch } = vi.hoisted(() => ({ apiFetch: vi.fn() }))
mockNuxtImport('useApiFetch', () => () => apiFetch)

afterEach(() => {
  apiFetch.mockReset()
  vi.useRealTimers()
  vi.restoreAllMocks()
})

function answer(id: string): SearchResponse {
  return { results: [{ region: id } as SearchResponse['results'][number]], players: [] }
}

async function mountSearch(options?: { limit?: number }) {
  const term = ref('')
  let search!: ReturnType<typeof useTruemainSearch>
  const wrapper = await mountSuspended(defineComponent({
    setup() {
      search = useTruemainSearch(term, options)
      return () => h('div')
    },
  }))
  return { term, search: () => search, wrapper }
}

async function type(term: { value: string }, value: string) {
  term.value = value
  await nextTick()
}

describe('useTruemainSearch', () => {
  it('drops a slow answer that lands after a newer keystroke', async () => {
    vi.useFakeTimers()
    let resolveSlow!: (value: SearchResponse) => void
    apiFetch
      .mockImplementationOnce(() => new Promise<SearchResponse>((resolve) => { resolveSlow = resolve }))
      .mockResolvedValueOnce(answer('fast'))
    const { term, search } = await mountSearch()

    await type(term, 'fak')
    await vi.advanceTimersByTimeAsync(SEARCH_DEBOUNCE_MS)
    const [, slowOptions] = apiFetch.mock.calls[0]!
    expect(search().status.value).toBe('pending')

    await type(term, 'faker')
    expect(slowOptions.signal.aborted).toBe(true)
    await vi.advanceTimersByTimeAsync(SEARCH_DEBOUNCE_MS)
    resolveSlow(answer('slow'))
    await vi.runAllTimersAsync()

    expect(apiFetch).toHaveBeenLastCalledWith('/truemains/search', expect.objectContaining({ query: { q: 'faker' } }))
    expect(search().results.value.map(row => row.region)).toEqual(['fast'])
    expect(search().status.value).toBe('success')
  })

  it('never fires the search a term dropped below the floor was waiting on', async () => {
    vi.useFakeTimers()
    const { term, search } = await mountSearch()

    await type(term, 'fa')
    expect(search().status.value).toBe('pending')
    await type(term, 'f')
    await vi.advanceTimersByTimeAsync(SEARCH_DEBOUNCE_MS * 2)

    expect(apiFetch).not.toHaveBeenCalled()
    expect(search().status.value).toBe('idle')
    expect(search().tooShort.value).toBe(true)
  })

  it('never fires the search once the palette closed', async () => {
    vi.useFakeTimers()
    const { term, wrapper } = await mountSearch()

    await type(term, 'faker')
    wrapper.unmount()
    await vi.advanceTimersByTimeAsync(SEARCH_DEBOUNCE_MS * 2)

    expect(apiFetch).not.toHaveBeenCalled()
  })

  it('surfaces and logs a failed search', async () => {
    vi.useFakeTimers()
    const failure = new Error('HTTP 502')
    const logged = vi.spyOn(console, 'error').mockImplementation(() => {})
    apiFetch.mockResolvedValueOnce(answer('kept')).mockRejectedValueOnce(failure)
    const { term, search } = await mountSearch()

    await type(term, 'fak')
    await vi.advanceTimersByTimeAsync(SEARCH_DEBOUNCE_MS)
    await type(term, 'faker')
    await vi.advanceTimersByTimeAsync(SEARCH_DEBOUNCE_MS)

    expect(search().status.value).toBe('error')
    expect(search().error.value).toBe(failure)
    expect(search().results.value).toEqual([])
    expect(logged).toHaveBeenCalledWith('[truemain-search] request failed', failure)
  })

  it('asks for the host\'s limit along with the term', async () => {
    vi.useFakeTimers()
    apiFetch.mockResolvedValueOnce(answer('one'))
    const { term } = await mountSearch({ limit: 25 })

    await type(term, 'faker#EUW')
    await vi.advanceTimersByTimeAsync(SEARCH_DEBOUNCE_MS)

    expect(apiFetch).toHaveBeenCalledWith('/truemains/search', expect.objectContaining({ query: { q: 'faker#EUW', limit: 25 } }))
  })
})
