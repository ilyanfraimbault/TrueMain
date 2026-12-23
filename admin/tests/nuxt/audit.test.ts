import type { AuditEventReadModel, AuditEventsReadModel } from '#site-shared/contract/api'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import AuditEventList from '~/components/audit/AuditEventList.vue'
import KnownPlayersHistory from '~/components/known-players/KnownPlayersHistory.vue'
import AuditPage from '~/pages/audit.vue'
import { emitModel } from './page-stubs'

// The operator-action trail in the running app: the timeline, the known-player
// History and the Audit page's filters, read through the real ops client.

const event = (overrides: Partial<AuditEventReadModel> = {}): AuditEventReadModel => ({
  id: 'e1',
  timestampUtc: '2026-10-25T10:00:00Z',
  actor: 'operator',
  action: 'rename_persona',
  label: 'Renamed a known player',
  targetType: 'Persona',
  targetId: 'p1',
  metadata: { from: 'Caps', to: 'Caps (G2)', slug: 'caps' },
  ...overrides,
})

const response = (entries: AuditEventReadModel[], total = entries.length): AuditEventsReadModel => ({
  entries,
  total,
  page: 1,
  pageSize: 50,
  actions: [{ name: 'rename_persona', label: 'Renamed a known player' }],
  actors: ['operator', 'auto', 'ingestor'],
  targetTypes: ['Persona', 'SeedRequest'],
})

const { endpoint } = vi.hoisted(() => ({ endpoint: { queries: [] as Record<string, unknown>[], answer: null as unknown } }))
registerEndpoint('/api/ops/audit-events', (e) => {
  endpoint.queries.push(getQuery(e))
  if (endpoint.answer instanceof Error) {
    throw endpoint.answer
  }
  return endpoint.answer
})
const lastQuery = () => endpoint.queries.at(-1)

beforeEach(() => {
  endpoint.queries = []
  endpoint.answer = response([event()], 120)
})

describe('AuditEventList', () => {
  it('draws when, who, what, the target link and the chips', async () => {
    const wrapper = await mountSuspended(AuditEventList, { props: { events: [event()], pending: false, emptyText: 'None.' } })
    const row = wrapper.find('[data-event]')
    expect(row.find('[data-actor]').text()).toBe('operator')
    expect(row.find('[data-label]').text()).toBe('Renamed a known player')
    expect(row.find('a[data-target]').attributes('href')).toBe('/known-players?player=p1')
    expect(row.find('[data-chip]').text()).toContain('Caps → Caps (G2)')
  })

  it('shows an unlinked target as text, hides it on demand, and says why it is empty', async () => {
    const plain = await mountSuspended(AuditEventList, { props: { events: [event({ targetType: 'Other' })], pending: false, emptyText: 'None.' } })
    expect(plain.find('span[data-target]').text()).toBe('Other')
    const hidden = await mountSuspended(AuditEventList, { props: { events: [event()], pending: false, emptyText: 'None.', showTarget: false } })
    expect(hidden.find('[data-target]').exists()).toBe(false)
    const empty = await mountSuspended(AuditEventList, { props: { events: [], pending: false, emptyText: 'None.' } })
    expect(empty.find('[data-empty]').text()).toBe('None.')
    const loading = await mountSuspended(AuditEventList, { props: { events: [], pending: true, emptyText: 'None.' } })
    expect(loading.find('[data-empty]').exists()).toBe(false)
  })
})

describe('KnownPlayersHistory', () => {
  it('reads the player\'s own trail and reloads when the panel edits it', async () => {
    endpoint.answer = response([event()], 30)
    const wrapper = await mountSuspended(KnownPlayersHistory, { props: { personaId: 'p1', version: 0 } })
    await flushPromises()
    expect(lastQuery()).toEqual({ targetType: 'Persona', targetId: 'p1', pageSize: '20' })
    expect(wrapper.text()).toContain('History · 30')
    expect(wrapper.find('[data-history-all]').attributes('href')).toBe('/audit?targetType=Persona&targetId=p1')
    expect(wrapper.find('[data-target]').exists()).toBe(false)

    await wrapper.setProps({ version: 1 })
    await flushPromises()
    expect(endpoint.queries).toHaveLength(2)
  })

  it('says when the history failed to load', async () => {
    endpoint.answer = new Error('down')
    const wrapper = await mountSuspended(KnownPlayersHistory, { props: { personaId: 'p1', version: 0 } })
    await flushPromises()
    expect(wrapper.text()).toContain('Failed to load this player\'s history')
  })
})

describe('the Audit page', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  async function mountPage() {
    const wrapper = await mountSuspended(AuditPage, { route: '/audit?targetType=Persona&targetId=p1' })
    await flushPromises()
    return wrapper
  }

  it('starts on the linked target and renders the trail, its count and the pager', async () => {
    const wrapper = await mountPage()
    expect(lastQuery()).toMatchObject({ targetType: 'Persona', targetId: 'p1', page: '1', pageSize: '50' })
    expect(wrapper.text()).toContain('120 actions')
    expect(wrapper.find('[data-target-filter]').text()).toContain('p1')
    expect(wrapper.findAll('[data-event]')).toHaveLength(1)
    expect(wrapper.text()).toContain('Page 1 of 3')
  })

  it('shows no count until the trail\'s page arrives', async () => {
    let answer!: (value: unknown) => void
    endpoint.answer = new Promise((resolve) => {
      answer = resolve
    })
    const wrapper = await mountSuspended(AuditPage, { route: '/audit' })
    await vi.waitFor(() => expect(endpoint.queries.length).toBeGreaterThan(0))
    await flushPromises()
    expect(wrapper.find('[data-count]').exists()).toBe(false)

    answer(response([event()], 120))
    await vi.waitFor(() => expect(wrapper.find('[data-count]').text()).toBe('120 actions'))
  })

  it('drops the target and every filter on Clear', async () => {
    const wrapper = await mountPage()
    const clear = wrapper.findAll('button').find(button => button.text() === 'Clear')
    await clear!.trigger('click')
    await flushPromises()
    expect(lastQuery()).toEqual({ page: '1', pageSize: '50' })
    expect(wrapper.find('[data-target-filter]').exists()).toBe(false)
    expect(wrapper.findAll('button').some(button => button.text() === 'Clear')).toBe(false)
  })

  it('keeps the window it sampled while paging, so a page is not a new window', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-26T00:00:00.000Z'))
    const wrapper = await mountPage()
    const vm = wrapper.vm as unknown as { filters: { since: string }, page: number }
    vm.filters.since = '24h'
    await flushPromises()
    expect(lastQuery()).toMatchObject({ since: '2026-10-25T00:00:00.000Z', page: '1' })

    vi.setSystemTime(new Date('2026-10-26T00:05:00.000Z'))
    vm.page = 2
    await flushPromises()
    expect(lastQuery()).toMatchObject({ since: '2026-10-25T00:00:00.000Z', page: '2' })
  })

  it('sends every toolbar filter and pages through the trail', async () => {
    const wrapper = await mountPage()
    await emitModel(wrapper, 'USelect', 'rename_persona', 'Action')
    await emitModel(wrapper, 'USelect', 'auto', 'Actor')
    await emitModel(wrapper, 'USelect', 'SeedRequest', 'Target')
    await emitModel(wrapper, 'USelect', '7d', 'Since')
    await emitModel(wrapper, 'UInput', 'caps', 'Search details')
    await vi.waitFor(() => expect(lastQuery()).toMatchObject({ action: 'rename_persona', actor: 'auto', targetType: 'SeedRequest', search: 'caps', page: '1' }))
    expect(lastQuery()?.since).toBeTypeOf('string')

    // The pager is gone while a new filter's page loads; it comes back with the answer.
    await vi.waitFor(() => emitModel(wrapper, 'UPagination', 2, 0, 'page'))
    await vi.waitFor(() => expect(lastQuery()).toMatchObject({ page: '2' }))
  })
})
