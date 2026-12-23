import { flushPromises } from '@vue/test-utils'
import { mockNuxtImport, mountSuspended } from '@nuxt/test-utils/runtime'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { DEFAULT_DIRECTORY_ORDER } from '#common/utils/table-sorting'
import { BuilderFallbackBuild, PageTierList } from '#components'

// A read's `useAsyncData` key is what its SSR payload and every other call of the same
// read share an entry by. The reads moved onto `useApiRead` / `useStaticFetch`
// keep the keys they had: each expectation below is the key the read built by hand
// before, written out.
const { requestFetch } = vi.hoisted(() => ({ requestFetch: vi.fn() }))
mockNuxtImport('useRequestFetch', () => () => requestFetch)

beforeEach(() => {
  requestFetch.mockReset().mockResolvedValue(null)
})

async function keysOf(run: () => unknown, route?: string): Promise<string[]> {
  let keys: string[] = []
  await mountSuspended(defineComponent({
    setup() {
      const nuxtApp = useNuxtApp()
      run()
      keys = Object.keys(nuxtApp._asyncData)
      return () => h('div')
    },
  }), { route })
  await flushPromises()
  return keys
}

// A read a component makes: its keys are known once the component has set up.
async function keysOfComponent(component: Component, props: Record<string, unknown> = {}, route?: string): Promise<string[]> {
  const wrapper = await mountSuspended(component, { props, route })
  await flushPromises()
  const keys = Object.keys(useNuxtApp()._asyncData)
  wrapper.unmount()
  return keys
}

type Filters = ReturnType<typeof useChampionFilters>['filters']

const championFilters = (truemainsOnly: boolean, opponentChampionId?: number) =>
  computed(() => ({ patch: '16.4', position: 'TOP', eloBracket: 'MASTER_PLUS', opponentChampionId, truemainsOnly })) as Filters
const faker = { kind: 'player', nameTag: 'Faker-KR1' } as const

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
    ['champion', () => useChampion(266, championFilters(true)), 'champion-global-266-16.4-TOP-MASTER_PLUS--truemains'],
    ['champion, opponent', () => useChampion(266, championFilters(false, 103)), 'champion-global-266-16.4-TOP-MASTER_PLUS-103-everyone'],
    ['player champion', () => useChampion(266, championFilters(false), faker), 'champion-Faker-KR1-266-16.4-TOP'],
    ['overview', () => useChampionOverview(), 'home-champion-overview'],
    ['seo name', () => useChampionSeoName(266, '16.4', null), 'champion-seo-name-266-16.4'],
    ['seo name, no patch', () => useChampionSeoName(266, null, null), 'champion-seo-name-266-none'],
    ['truemain identity', () => useTruemainPageIndexing(computed(() => 'Faker-KR1'), nameTag => `/truemains/${nameTag}`), 'truemain-identity-Faker-KR1'],
    ['leaderboard', () => useTruemainsLeaderboard(1), 'truemains-leaderboard-1-25-all-all-all-all-rank'],
    ['leaderboard, filtered', () => useTruemainsLeaderboard(2, { pageSize: 5, region: 'korea', position: 'TOP', championId: 266, otpOnly: true, sort: 'kda' }), 'truemains-leaderboard-2-5-korea-TOP-266-otp-kda'],
    ['apex cutoffs', () => useApexCutoffs('EUW1'), 'apex-cutoffs-EUW1-90'],
    ['apex cutoffs, no platform', () => useApexCutoffs(null, 30), 'apex-cutoffs-none-30'],
    ['server-rendered profile', () => useTruemainProfile('Faker-KR1', { ssr: true }), 'truemain-profile-Faker-KR1'],
  ])('keeps the %s key', async (_name, run, key) => {
    expect(await keysOf(run)).toContain(key)
  })

  it('keeps the known player key', async () => {
    expect(await keysOf(() => useKnownPlayer(), '/players/Faker')).toContain('player-faker')
  })

  it.each<[string, string]>([
    ['/champions/tierlist', 'champion-tierlist-latest-all-MASTER_PLUS-truemains'],
    ['/champions/tierlist?patch=16.4&position=TOP&elo=emerald_plus&everyone=1', 'champion-tierlist-16.4-TOP-EMERALD_PLUS-everyone'],
  ])('keeps the tier list key on %s', async (route, key) => {
    expect(await keysOfComponent(PageTierList, {}, route)).toContain(key)
  })

  it.each<[string, Record<string, unknown>, string]>([
    ['standard build', { championId: 266, position: 'TOP', championName: null }, 'builder-fallback-266-TOP-'],
    ['matchup slice', { championId: 266, position: 'TOP', championName: null, opponentChampionId: 103 }, 'builder-fallback-266-TOP-103'],
  ])('keeps the fallback build key for the %s', async (_name, props, key) => {
    expect(await keysOfComponent(BuilderFallbackBuild, props)).toContain(key)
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
    ['champion', () => useChampion(267, championFilters(true)), '/champions/267?eloBracket=MASTER_PLUS&patch=16.4&position=TOP&truemainsOnly=true'],
    ['player champion', () => useChampion(267, championFilters(false), faker), '/truemains/Faker-KR1/champions/267?patch=16.4&position=TOP'],
    // One key for every call, answered once by the key test: cleared so it asks again.
    ['overview', () => { clearNuxtData('home-champion-overview'); return useChampionOverview() }, '/champions/overview'],
    ['seo name', () => useChampionSeoName(267, '16.4', null), '/static/267?patch=16.4'],
    ['seo name, no patch', () => useChampionSeoName(268, undefined, null), '/static/268'],
    ['truemain identity', () => useTruemainPageIndexing(computed(() => 'Faker#KR1'), nameTag => `/truemains/${nameTag}`), '/truemain-identity/Faker%23KR1'],
    ['leaderboard', () => useTruemainsLeaderboard(3, { pageSize: 5, region: 'korea', position: 'TOP', championId: 266, otpOnly: true, sort: 'kda' }), '/truemains?championId=266&otpOnly=true&page=3&pageSize=5&position=TOP&region=korea&sort=kda'],
    ['apex cutoffs', () => useApexCutoffs('KR'), '/ladder/KR/apex-cutoffs?days=90'],
    ['server-rendered profile', () => useTruemainProfile('Faker#KR2', { ssr: true }), '/truemains/Faker%23KR2/profile'],
  ])('asks the %s read as before', async (_name, run, request) => {
    await keysOf(run)
    expect(requestsMade()).toContain(request)
  })

  it('asks the known player read as before', async () => {
    await keysOf(() => useKnownPlayer(), '/players/Caps')
    expect(requestsMade()).toContain('/players/caps')
  })

  it('asks the tier list read as before', async () => {
    await keysOfComponent(PageTierList, {}, '/champions/tierlist?patch=16.5&position=MIDDLE&elo=emerald_plus&everyone=1')
    expect(requestsMade()).toContain('/champions/tierlist?eloBracket=EMERALD_PLUS&patch=16.5&position=MIDDLE&truemainsOnly=false')
  })

  it.each<[string, Record<string, unknown>, string]>([
    ['standard build', { championId: 103, position: 'MIDDLE', championName: null }, '/champions/103?position=MIDDLE'],
    ['matchup slice', { championId: 103, position: 'MIDDLE', championName: null, opponentChampionId: 238 }, '/champions/103?opponentChampionId=238&position=MIDDLE'],
  ])('asks the fallback build read as before for the %s', async (_name, props, request) => {
    await keysOfComponent(BuilderFallbackBuild, props)
    expect(requestsMade()).toContain(request)
  })

  it.each<[string, () => unknown]>([
    ['synergies, no lane', () => useChampionSynergies(266, null)],
    ['scaling, shut', () => useChampionScaling(266, 'TOP', null, false)],
    ['trend, shut', () => useChampionTrend(266, 'TOP', false)],
    ['mains comparison, no account', () => useChampionMainsComparison(266, '  ')],
    ['apex cutoffs, no platform', () => useApexCutoffs(null)],
    ['server-rendered profile, no name', () => useTruemainProfile('', { ssr: true })],
  ])('makes no request for the %s read', async (_name, run) => {
    await keysOf(run)
    expect(requestsMade()).toEqual([])
  })
})
