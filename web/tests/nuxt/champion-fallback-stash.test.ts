import { flushPromises } from '@vue/test-utils'
import { mockNuxtImport, mountSuspended } from '@nuxt/test-utils/runtime'
import { beforeEach, describe, expect, it, vi } from 'vitest'

// A filtered champion slice that 404s falls back to the champion's default slice and
// stashes it under that slice's key; once the page drops the dead patch/position, the
// key flips onto the stash and the read answers from it without asking again.
const { requestFetch } = vi.hoisted(() => ({ requestFetch: vi.fn() }))
mockNuxtImport('useRequestFetch', () => () => requestFetch)

type Filters = ReturnType<typeof useChampionFilters>['filters']

const fallbackSlice = { championId: 266, patch: '16.3', position: 'TOP', builds: [] }

beforeEach(() => {
  requestFetch.mockReset().mockImplementation(async (_path: string, options: { query?: { patch?: string } }) => {
    if (options.query?.patch) throw Object.assign(new Error('Not Found'), { statusCode: 404 })
    return fallbackSlice
  })
})

describe('the champion read', () => {
  it('answers the dropped-filters key from the 404 fallback stash', async () => {
    const slice = ref<{ patch?: string, position?: string }>({ patch: '16.4', position: 'TOP' })
    const filters = computed(() => ({ ...slice.value, eloBracket: 'MASTER_PLUS', opponentChampionId: undefined, truemainsOnly: true })) as Filters
    let read!: ReturnType<typeof useChampion>
    await mountSuspended(defineComponent({
      setup() {
        read = useChampion(266, filters)
        return () => h('div')
      },
    }))
    await vi.waitFor(() => expect(read.status.value).toBe('success'))
    expect(read.data.value).toEqual(fallbackSlice)
    expect(requestFetch).toHaveBeenCalledTimes(2)

    slice.value = {}
    await flushPromises()

    expect(read.data.value).toEqual(fallbackSlice)
    expect(read.notEnoughData.value).toBe(false)
    expect(requestFetch).toHaveBeenCalledTimes(2)
  })

  it('reads an unknown player as not enough data, not as a failure', async () => {
    requestFetch.mockRejectedValue(Object.assign(new Error('Not Found'), { statusCode: 404 }))
    const filters = computed(() => ({ patch: '16.4', position: 'TOP', eloBracket: 'ALL', opponentChampionId: undefined, truemainsOnly: false })) as Filters
    let read!: ReturnType<typeof useChampion>
    await mountSuspended(defineComponent({
      setup() {
        read = useChampion(266, filters, { kind: 'player', nameTag: 'Nobody-EUW' })
        return () => h('div')
      },
    }))
    await vi.waitFor(() => expect(read.status.value).toBe('success'))

    expect(read.notEnoughData.value).toBe(true)
    expect(read.error.value).toBeFalsy()
  })
})
