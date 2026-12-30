import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { stubGlobals, stubReactivity } from './nuxt-stubs'

/** The reads of TrueMain while its edge answers that it is being updated. */

const ipc = vi.hoisted(() => ({ invoke: vi.fn() }))
vi.mock('@tauri-apps/api/core', () => ({ invoke: ipc.invoke, convertFileSrc: (path: string) => path }))
vi.mock('@tauri-apps/api/event', () => ({ listen: vi.fn(async () => () => {}) }))

const PROBE = '/champions/damage-profiles'
const maintenance = { kind: 'maintenance', message: 'TrueMain answered 503 Service Unavailable' }

let site: 'updating' | 'lost' | 'up'
const asked = () => ipc.invoke.mock.calls.map(([, args]) => (args as { path: string }).path)

async function load() {
  const { untilBack, useMaintenance } = await import('~/composables/useMaintenance')
  stubGlobals({ untilBack, useMaintenance })
  const { trackLoad, useLoadActivity } = await import('~/composables/useLoadActivity')
  stubGlobals({ trackLoad })
  const { apiGet, useApiFetch } = await import('~/composables/useApi')
  return { apiGet, useApiFetch, underway: useMaintenance().underway, loading: useLoadActivity().loading }
}

beforeEach(() => {
  vi.resetModules()
  vi.useFakeTimers()
  stubReactivity()
  stubGlobals({ insideTauri: () => true })
  site = 'updating'
  ipc.invoke.mockReset()
  ipc.invoke.mockImplementation(async (_name: string, { path }: { path: string }) => {
    if (site === 'updating') throw maintenance
    if (site === 'lost') throw { kind: 'unreachable', message: 'could not reach TrueMain' }
    return { path }
  })
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('a read made while TrueMain is being updated', () => {
  it('waits, says so, and is answered once the site is back', async () => {
    const { apiGet, underway, loading } = await load()
    const read = apiGet('/champions/tierlist')
    await vi.advanceTimersByTimeAsync(0)
    expect(underway.value).toBe(true)
    expect(loading.value).toBe(false)

    await vi.advanceTimersByTimeAsync(12_000)
    expect(asked()).toEqual(['/champions/tierlist', PROBE, PROBE])

    site = 'up'
    await vi.advanceTimersByTimeAsync(5_000)
    expect(await read).toEqual({ path: '/champions/tierlist' })
    expect(underway.value).toBe(false)
  })

  it('shares one probe with every other read waiting', async () => {
    const { apiGet } = await load()
    const reads = Promise.all([apiGet('/truemains'), apiGet('/champions/tierlist')])
    await vi.advanceTimersByTimeAsync(4_000)
    site = 'up'
    await vi.advanceTimersByTimeAsync(1_000)

    expect(await reads).toEqual([{ path: '/truemains' }, { path: '/champions/tierlist' }])
    expect(asked().filter(path => path === PROBE)).toHaveLength(1)
  })

  it('never reads as "not found" on a page that takes an error status for one', async () => {
    const { useApiFetch } = await load()
    const settled = vi.fn()
    void useApiFetch()('/truemains/Faker-KR1/profile', { ignoreResponseError: true }).then(settled, settled)
    await vi.advanceTimersByTimeAsync(20_000)
    expect(settled).not.toHaveBeenCalled()
  })

  it('is given up when its caller moves on, and never sent again', async () => {
    const { apiGet, underway } = await load()
    const controller = new AbortController()
    const read = apiGet('/truemains', {}, { signal: controller.signal })
    const refused = expect(read).rejects.toThrow('superseded')
    await vi.advanceTimersByTimeAsync(0)
    controller.abort(new Error('superseded'))
    await refused

    site = 'up'
    await vi.advanceTimersByTimeAsync(5_000)
    expect(underway.value).toBe(false)
    expect(asked()).toEqual(['/truemains', PROBE])
  })

  it('fails at once for a caller with another source, and still says so', async () => {
    const { apiGet, underway } = await load()
    await expect(apiGet('/truemains', {}, { failWhileUpdating: true })).rejects.toBeDefined()
    expect(underway.value).toBe(true)
  })

  it('gives up on a connection that stays lost', async () => {
    const { apiGet, underway } = await load()
    const refused = expect(apiGet('/truemains')).rejects.toBe('could not reach TrueMain')
    await vi.advanceTimersByTimeAsync(0)
    site = 'lost'
    await vi.advanceTimersByTimeAsync(15_000)
    await refused
    expect(underway.value).toBe(false)
  })

  it('keeps waiting through a connection lost for a moment', async () => {
    const { apiGet, underway } = await load()
    const read = apiGet('/truemains')
    await vi.advanceTimersByTimeAsync(0)
    site = 'lost'
    await vi.advanceTimersByTimeAsync(5_000)
    expect(underway.value).toBe(true)

    site = 'up'
    await vi.advanceTimersByTimeAsync(5_000)
    expect(await read).toEqual({ path: '/truemains' })
  })
})

describe('what the player sees meanwhile', () => {
  it('is a line over the page, gone once the site is back', async () => {
    const { apiGet } = await load()
    const { default: AppMaintenanceNotice } = await import('../app/components/AppMaintenanceNotice.vue')
    const wrapper = mount(AppMaintenanceNotice)
    expect(wrapper.text()).toBe('')

    void apiGet('/truemains')
    await vi.advanceTimersByTimeAsync(0)
    expect(wrapper.get('[role=status]').text()).toContain('TrueMain is being updated.')

    site = 'up'
    await vi.advanceTimersByTimeAsync(5_000)
    expect(wrapper.text()).toBe('')
  })
})

describe('any other failure', () => {
  it('stays an error, a 503 of the application included', async () => {
    const { apiGet, underway } = await load()
    ipc.invoke.mockRejectedValue({ kind: 'answered', status: 503, message: 'TrueMain answered 503' })
    await expect(apiGet('/truemains')).rejects.toMatchObject({ statusCode: 503 })
    expect(underway.value).toBe(false)
  })
})
