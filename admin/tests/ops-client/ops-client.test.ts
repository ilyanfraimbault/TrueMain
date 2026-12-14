import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, reactive, ref, toValue } from 'vue'
import { fillPath } from '#site-shared/contract/routes'
import * as accounts from '~/composables/useOpsAccounts'
import * as audit from '~/composables/useOpsAudit'
import * as dataQuality from '~/composables/useOpsDataQuality'
import * as personas from '~/composables/useOpsPersonas'
import * as stats from '~/composables/useOps'

// The admin's one ops client: every read and write reaches the backend route the
// contract names, with its `{name}` segments filled and encoded, its query and its body.

const fetcher = vi.fn()
const useFetch = vi.fn()
const payload = { data: {} as Record<string, unknown> }

beforeEach(() => {
  fetcher.mockReset().mockResolvedValue({})
  useFetch.mockReset().mockImplementation(() => ({ status: ref('success'), data: ref(null) }))
  vi.stubGlobal('$fetch', fetcher)
  vi.stubGlobal('useFetch', useFetch)
  payload.data = reactive({})
  vi.stubGlobal('useNuxtApp', () => ({ payload }))
  vi.stubGlobal('computed', computed)
  vi.stubGlobal('toValue', toValue)
  vi.stubGlobal('useOps', stats.useOps)
  vi.stubGlobal('opsCall', stats.opsCall)
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('fillPath', () => {
  it('encodes each segment', () => {
    expect(fillPath('/accounts/{nameTag}', { nameTag: 'Faker#KR 1' })).toBe('/accounts/Faker%23KR%201')
  })

  it('refuses a template whose segment is missing', () => {
    expect(() => fillPath('/personas/{id}/links/{linkId}', { id: 'p' })).toThrow('linkId')
  })
})

describe('one-off calls', () => {
  const cases: [string, () => Promise<unknown>, string, Record<string, unknown>][] = [
    ['candidate detail', () => accounts.getCandidateDetail('c 1'), '/api/ops/candidates/c%201', { method: 'GET' }],
    ['account explorer', () => accounts.getAccountExplorer('Faker#KR1', 'KR'), '/api/ops/accounts/Faker%23KR1', { method: 'GET', query: { region: 'KR' } }],
    ['account explorer, any region', () => accounts.getAccountExplorer('Faker#KR1'), '/api/ops/accounts/Faker%23KR1', { method: 'GET', query: undefined }],
    ['seed request', () => accounts.getSeedRequest('s1'), '/api/ops/accounts/seed/s1', { method: 'GET' }],
    ['seed', () => accounts.seedAccount({ gameName: 'A', tagLine: 'B', platformId: 'EUW1' }), '/api/ops/accounts/seed', { method: 'POST', body: { gameName: 'A', tagLine: 'B', platformId: 'EUW1' } }],
    ['audit trail', () => audit.getAuditEvents({ targetId: 'p1' }), '/api/ops/audit-events', { method: 'GET', query: { targetId: 'p1' } }],
    ['aggregate freshness', () => dataQuality.getAggregateFreshness(), '/api/ops/data-quality/aggregate-freshness', { method: 'GET' }],
    ['match data quality', () => dataQuality.getMatchDataQuality('EUW1_1'), '/api/ops/data-quality/match/EUW1_1', { method: 'GET' }],
    ['conflict', () => personas.getPersonaConflict('k1'), '/api/ops/personas/conflicts/k1', { method: 'GET' }],
    ['resolve', () => personas.resolvePersonaConflict('k1', { action: 'merge', keep: 'owner' }), '/api/ops/personas/conflicts/k1/resolve', { method: 'POST', body: { action: 'merge', keep: 'owner' } }],
    ['bulk preview', () => personas.previewBulkResolve(20), '/api/ops/personas/conflicts/bulk-resolve/preview', { method: 'GET', query: { minScore: 20 } }],
    ['bulk resolve', () => personas.bulkResolvePersonaConflicts({ ids: ['k1'], minScore: 20 }), '/api/ops/personas/conflicts/bulk-resolve', { method: 'POST', body: { ids: ['k1'], minScore: 20 } }],
    ['auto-merge', () => personas.autoMergePersonaConflicts(), '/api/ops/personas/conflicts/auto-merge', { method: 'POST' }],
    ['homonym merge', () => personas.mergePersonaHomonyms({ keepId: 'a', mergeIds: ['b'] }), '/api/ops/personas/homonyms/merge', { method: 'POST', body: { keepId: 'a', mergeIds: ['b'] } }],
    ['homonym distinct', () => personas.markPersonaHomonymsDistinct({ personaIds: ['a', 'b'] }), '/api/ops/personas/homonyms/distinct', { method: 'POST', body: { personaIds: ['a', 'b'] } }],
    ['palette search', () => personas.searchPersonas('caps', 5), '/api/ops/personas', { method: 'GET', query: { search: 'caps', pageSize: 5 } }],
    ['persona', () => personas.getPersona('p1'), '/api/ops/personas/p1', { method: 'GET' }],
    ['create', () => personas.createPersona({ slug: 's', displayName: 'S' }), '/api/ops/personas', { method: 'POST', body: { slug: 's', displayName: 'S' } }],
    ['rename', () => personas.renamePersona('p1', 'New'), '/api/ops/personas/p1', { method: 'PATCH', body: { displayName: 'New' } }],
    ['remove', () => personas.removePersona('p1', false), '/api/ops/personas/p1', { method: 'DELETE', query: undefined }],
    ['take down', () => personas.removePersona('p1', true), '/api/ops/personas/p1', { method: 'DELETE', query: { takedown: true } }],
    ['add link', () => personas.addPersonaLink('p1', { kind: 'twitch', url: 'https://twitch.tv/x' }), '/api/ops/personas/p1/links', { method: 'POST', body: { kind: 'twitch', url: 'https://twitch.tv/x' } }],
    ['remove link', () => personas.removePersonaLink('p1', 'l/1'), '/api/ops/personas/p1/links/l%2F1', { method: 'DELETE' }],
    ['add account', () => personas.addPersonaAccount('p1', { gameName: 'A', tagLine: 'B', platformId: 'KR' }), '/api/ops/personas/p1/accounts', { method: 'POST', body: { gameName: 'A', tagLine: 'B', platformId: 'KR' } }],
    ['unlink account', () => personas.unlinkPersonaAccount('p1', 'a1'), '/api/ops/personas/p1/accounts/a1', { method: 'DELETE' }],
  ]

  it.each(cases)('%s', async (_, call, url, options) => {
    await call()
    expect(fetcher).toHaveBeenCalledWith(url, expect.objectContaining(options))
  })
})

describe('watched reads', () => {
  it('reaches the route under the browser-facing proxy, keyed by path and query', () => {
    stats.useOps('/riot-usage', { window: '24h' })
    const [url, options] = useFetch.mock.calls[0]!
    expect(url).toBe('/api/ops/riot-usage')
    expect(options.key.value).toBe('ops:/riot-usage:{"window":"24h"}')
  })

  it('follows a reactive filter and drops the empty ones', () => {
    const page = ref(1)
    stats.useOps('/process-runs', () => ({ page: page.value, processName: undefined }))
    const query = useFetch.mock.calls[0]![1].query
    expect(query.value).toEqual({ page: 1 })
    page.value = 3
    expect(query.value).toEqual({ page: 3 })
  })

  it('reads as pending only while nothing is on screen', () => {
    useFetch.mockImplementation(() => ({ status: ref('pending'), data: ref(null) }))
    const fetched = stats.useOps('/stats/overview')
    expect(fetched.pending.value).toBe(true)
    payload.data['ops:/stats/overview'] = { total: 1 }
    expect(fetched.pending.value).toBe(false)
    expect(fetched.refreshing.value).toBe(true)
  })

  it('draws the payload Nuxt holds for its current key, never useFetch\'s carried-over data', () => {
    payload.data['ops:/riot-usage:{"window":"24h"}'] = { total: 1 }
    const window = ref('24h')
    useFetch.mockImplementation(() => ({ status: ref('pending'), data: ref({ total: 1 }) }))
    const fetched = stats.useOps('/riot-usage', () => ({ window: window.value }))
    expect(fetched.data.value).toEqual({ total: 1 })
    expect(useFetch.mock.calls[0]![1].dedupe).toBe('defer')
    window.value = '7d'
    expect(fetched.data.value).toBeUndefined()
    expect(fetched.pending.value).toBe(true)
  })

  it('sends an explicit refresh even while a request is in flight', async () => {
    const refresh = vi.fn()
    useFetch.mockImplementation(() => ({ status: ref('pending'), data: ref(null), refresh }))
    await stats.useOps('/stats/overview').refresh()
    expect(refresh).toHaveBeenCalledWith({ dedupe: 'cancel' })
  })

  it('draws nothing measured as null, never as an empty payload', () => {
    useFetch.mockImplementation(() => ({ status: ref('error'), data: ref(undefined) }))
    const fetched = stats.useOps('/riot-usage', { window: '24h' })
    expect(fetched.lastGood.value).toBeNull()
    payload.data['ops:/riot-usage:{"window":"24h"}'] = { total: 1 }
    expect(fetched.lastGood.value).toEqual({ total: 1 })
  })
})

describe('cleanQuery', () => {
  it('drops the unset filters and keeps zero and false', () => {
    expect(stats.cleanQuery({ a: undefined, b: null, c: '', d: 0, e: false, f: 'x' })).toEqual({ d: 0, e: false, f: 'x' })
  })

  it('keys a read without a query by its path alone', () => {
    expect(stats.opsDataKey('/stats/overview')).toBe('ops:/stats/overview')
  })
})
