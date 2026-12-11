import { flushPromises } from '@vue/test-utils'
import { mockNuxtImport, mountSuspended } from '@nuxt/test-utils/runtime'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { DEFAULT_DIRECTORY_ORDER } from '#common/utils/table-sorting'

// A read's `useAsyncData` key is what its SSR payload and every other call of the same
// read share an entry by (#1619). The reads moved onto `useApiRead` / `useStaticFetch`
// keep the keys they had: each expectation below is the key the read built by hand
// before, written out.
const { requestFetch } = vi.hoisted(() => ({ requestFetch: vi.fn() }))
mockNuxtImport('useRequestFetch', () => () => requestFetch)

beforeEach(() => {
  requestFetch.mockReset().mockResolvedValue(null)
})

async function keysOf(run: () => unknown): Promise<string[]> {
  let keys: string[] = []
  await mountSuspended(defineComponent({
    setup() {
      const nuxtApp = useNuxtApp()
      run()
      keys = Object.keys(nuxtApp._asyncData)
      return () => h('div')
    },
  }))
  await flushPromises()
  return keys
}

type Filters = ReturnType<typeof useChampionFilters>['filters']

describe('read keys', () => {
  it.each<[string, () => unknown, string]>([
    ['synergies', () => useChampionSynergies(266, 'TOP', { partnerPosition: 'JUNGLE', eloBracket: 'MASTER_PLUS', patch: '16.4' }), 'champion-synergies-266-TOP-JUNGLE-MASTER_PLUS-16.4'],
    ['synergies, no lane', () => useChampionSynergies(266, null), 'champion-synergies-266----'],
    ['trios', () => useChampionTrioSynergies(266, 'BOTTOM', 412, 'UTILITY', { patch: '16.4' }), 'champion-trio-synergies-266-BOTTOM-412-UTILITY--16.4'],
    ['scaling', () => useChampionScaling(266, 'TOP', '16.4', true, 'MASTER_PLUS'), 'champion-scaling|266|TOP|16.4|MASTER_PLUS'],
    ['scaling, shut', () => useChampionScaling(266, null, null, false), 'champion-scaling|266|||'],
    ['tier', () => useChampionTier({ championId: 103, position: 'MIDDLE', patch: '16.20', eloBracket: 'EMERALD_PLUS', truemainsOnly: false }), 'champion-tier-pageSize=1&championId=103&patch=16.20&position=MIDDLE&eloBracket=EMERALD_PLUS&truemainsOnly=false'],
    ['matchups', () => useChampionMatchups(266, 'TOP', { eloBracket: 'MASTER_PLUS', patch: '16.4', opponentChampionId: 103 }), 'champion-matchups-global-266-TOP-103-MASTER_PLUS-16.4'],
    ['player matchups', () => useChampionMatchups(266, 'TOP', { nameTag: 'Faker-KR1', eloBracket: 'MASTER_PLUS', patch: '16.4' }), 'champion-matchups-Faker-KR1-266-TOP---16.4'],
    ['mains comparison', () => useChampionMainsComparison(266, ' Faker#KR1 ', { position: 'MIDDLE' }), 'champion-mains-comparison-266-Faker#KR1--MIDDLE'],
    ['build summary', () => useChampionBuildSummary(computed(() => 266), computed(() => ({ patch: '16.4', position: 'TOP', eloBracket: 'MASTER_PLUS', opponentChampionId: undefined, truemainsOnly: true })) as Filters), 'champion-build-summary-266-16.4-TOP-MASTER_PLUS--truemains'],
    ['player performance', () => usePlayerChampionPerformance('Faker-KR1', 266, { patch: '16.4' }), 'player-champion-performance-Faker-KR1-266-16.4-'],
    ['trend', () => useChampionTrend(266, 'TOP', true, { eloBracket: 'MASTER_PLUS', truemainsOnly: false }), 'champion-trend-266-TOP-MASTER_PLUS-everyone'],
    ['item context', () => useChampionItemContext(266, 'TOP', '16.4'), 'champion-item-context|266|TOP|16.4'],
    ['match detail', () => useMatchDetail('Faker-KR1', 'EUW1_123'), 'match-detail-Faker-KR1-EUW1_123'],
    ['directory', () => useChampionDirectory({ patch: '16.4', eloBracket: 'MASTER_PLUS', truemainsOnly: true, position: 'TOP', championId: null, order: DEFAULT_DIRECTORY_ORDER, page: 2, pageSize: 50 }), 'champion-directory-pageSize=50&patch=16.4&position=TOP&eloBracket=MASTER_PLUS&page=2'],
    ['champion static', () => useChampionStatic(266, '16.4'), 'champion-static-266-16.4'],
    ['champion list', () => useChampionStaticList(), 'champion-static-list'],
    ['versions', () => useDDragonVersions(), 'ddragon-versions'],
    ['rune tree', () => useStaticRuneTree(null), 'rune-tree-latest'],
    ['items', () => useStaticItems('16.4'), 'static-items-16.4'],
  ])('keeps the %s key', async (_name, run, key) => {
    expect(await keysOf(run)).toContain(key)
  })
})

// The request each read makes — path and query — is the one it made by hand before.
// Values compare as the URL carries them (`partner=412` whether built from a string
// or a number).
function requestsMade(): string[] {
  return requestFetch.mock.calls.map((call) => {
    const [path, options] = call as [string, { query?: Record<string, unknown> } | undefined]
    const query = Object.entries(options?.query ?? {})
      .filter(([, value]) => value !== undefined)
      .map(([name, value]) => `${name}=${String(value)}`)
      .sort()
      .join('&')
    return query ? `${path}?${query}` : path
  })
}

describe('read requests', () => {
  it.each<[string, () => unknown, string]>([
    ['synergies', () => useChampionSynergies(266, 'TOP', { partnerPosition: 'JUNGLE', eloBracket: 'MASTER_PLUS', patch: '16.4' }), '/champions/266/synergies?eloBracket=MASTER_PLUS&partnerPosition=JUNGLE&patch=16.4&position=TOP'],
    ['trios', () => useChampionTrioSynergies(266, 'BOTTOM', 412, 'UTILITY', { patch: '16.4' }), '/champions/266/synergies/trios?partner=412&partnerPosition=UTILITY&patch=16.4&position=BOTTOM'],
    ['scaling', () => useChampionScaling(266, 'TOP', '16.4', true, 'MASTER_PLUS'), '/champions/266/scaling?eloBracket=MASTER_PLUS&patch=16.4&position=TOP'],
    // Another slice than the key test's: an awaited read answered once is served from the payload.
    ['tier', () => useChampionTier({ championId: 103, position: 'MIDDLE', patch: '16.21', eloBracket: 'EMERALD_PLUS', truemainsOnly: false }), '/champions/directory?championId=103&eloBracket=EMERALD_PLUS&pageSize=1&patch=16.21&position=MIDDLE&truemainsOnly=false'],
    ['matchups', () => useChampionMatchups(266, 'TOP', { eloBracket: 'MASTER_PLUS', patch: '16.4', opponentChampionId: 103 }), '/champions/266/matchups?eloBracket=MASTER_PLUS&opponent=103&patch=16.4&position=TOP'],
    ['player matchups', () => useChampionMatchups(266, 'TOP', { nameTag: 'Faker#KR1', eloBracket: 'MASTER_PLUS', patch: '16.4' }), '/truemains/Faker%23KR1/champions/266/matchups?patch=16.4&position=TOP'],
    ['mains comparison', () => useChampionMainsComparison(266, ' Faker#KR1 ', { position: 'MIDDLE' }), '/champions/266/mains-comparison?account=Faker#KR1&position=MIDDLE'],
    ['build summary', () => useChampionBuildSummary(computed(() => 266), computed(() => ({ patch: '16.4', position: 'TOP', eloBracket: 'MASTER_PLUS', opponentChampionId: undefined, truemainsOnly: false })) as Filters), '/champion-summary/266?eloBracket=MASTER_PLUS&patch=16.4&position=TOP&truemainsOnly=false'],
    ['player performance', () => usePlayerChampionPerformance('Faker-KR1', 266, { patch: '16.4' }), '/truemains/Faker-KR1/champions/266/performance?patch=16.4'],
    ['trend', () => useChampionTrend(266, 'TOP', true, { eloBracket: 'MASTER_PLUS', truemainsOnly: false }), '/champions/266/trend?eloBracket=MASTER_PLUS&position=TOP&truemainsOnly=false'],
    ['item context', () => useChampionItemContext(266, 'TOP', '16.4'), '/champions/266/item-context?patch=16.4&position=TOP'],
    ['match detail', () => useMatchDetail('Faker-KR1', 'EUW1_123'), '/truemains/Faker-KR1/matches/EUW1_123'],
    ['directory', () => useChampionDirectory({ patch: '16.4', eloBracket: 'MASTER_PLUS', truemainsOnly: true, position: 'TOP', championId: null, order: DEFAULT_DIRECTORY_ORDER, page: 3, pageSize: 50 }), '/champions/directory?eloBracket=MASTER_PLUS&page=3&pageSize=50&patch=16.4&position=TOP'],
  ])('asks the %s read as before', async (_name, run, request) => {
    await keysOf(run)
    expect(requestsMade()).toContain(request)
  })

  it.each<[string, () => unknown]>([
    ['synergies, no lane', () => useChampionSynergies(266, null)],
    ['scaling, shut', () => useChampionScaling(266, 'TOP', null, false)],
    ['trend, shut', () => useChampionTrend(266, 'TOP', false)],
    ['mains comparison, no account', () => useChampionMainsComparison(266, '  ')],
  ])('makes no request for the %s read', async (_name, run) => {
    await keysOf(run)
    expect(requestsMade()).toEqual([])
  })
})
