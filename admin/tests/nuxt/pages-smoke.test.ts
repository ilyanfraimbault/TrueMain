import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { getQuery } from 'h3'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { Component } from 'vue'
import AggregationPage from '~/pages/aggregation.vue'
import AnalyticsPage from '~/pages/analytics.vue'
import ChampionsPage from '~/pages/champions.vue'
import ConfigurationPage from '~/pages/configuration.vue'
import DataQualityPage from '~/pages/data-quality.vue'
import DatabasePage from '~/pages/database.vue'
import DesktopPage from '~/pages/desktop.vue'
import HealthPage from '~/pages/health.vue'
import PatchCoveragePage from '~/pages/patch-coverage.vue'
import { emitModel, pageStubs } from './page-stubs'

vi.mock('../../node_modules/nuxt-charts/dist/runtime/vue-chrts.js', async () => (await import('./page-stubs')).chartStubs)

// Every single-read page of the portal sits in the shared `AdminPage` frame: it mounts,
// draws its title, and its navbar button re-reads what the page shows. The pages with a
// richer payload are pinned in their own files; here each read answers what the page
// needs to draw, or nothing (the page then says the read failed).

const { reads } = vi.hoisted(() => ({ reads: [] as { path: string, query: Record<string, unknown> }[] }))
function serve(path: string, answer: () => unknown) {
  registerEndpoint(`/api/ops${path}`, (event) => {
    reads.push({ path, query: getQuery(event) })
    return answer()
  })
}
const readsOf = (path: string) => reads.filter(read => read.path === path)

serve('/desktop/usage', () => ({
  windowDays: 30,
  usageRetentionDays: 90,
  earliestDayUtc: '2026-10-01T00:00:00Z',
  active: { today: 3, last7Days: 10, last30Days: 25 },
  totals: { activeInstallDays: 40, openMinutes: 4000, downloadsMac: 12, downloadsWindows: 30, newInstalls: 8, installs: 25, launches: 90 },
  days: [{ dayUtc: '2026-10-25T00:00:00Z', activeInstalls: 3, downloadsMac: 1, downloadsWindows: 2 }],
  versions: [{ key: '0.4.0', installs: 20 }],
  operatingSystems: [{ key: 'windows', installs: 18 }, { key: 'haiku', installs: 1 }],
  downloadVersions: [{ version: '0.4.0', mac: 12, windows: 30 }],
  pages: [{ key: 'home', label: 'Home', count: 40, installs: 20 }, { key: 'settings', label: 'Settings', count: 0, installs: 0 }],
  features: [],
}))
serve('/stats/champions', () => [
  { championId: 1, name: 'Annie', games: 120, mains: 4, otps: 1 },
  { championId: 2, name: 'Olaf', games: 80, mains: 2, otps: 0 },
])
serve('/db/tables', () => null)
serve('/db/history', () => null)
serve('/patch-coverage', () => null)
serve('/configuration', () => null)
serve('/stats/aggregations', () => null)
serve('/pipeline-health', () => null)
serve('/health-alerts', () => null)
serve('/data-quality/incomplete-matches/counts', () => null)
serve('/data-quality/detectors', () => null)

beforeEach(() => {
  reads.length = 0
})

async function mountPage(page: Component, route: string) {
  const wrapper = await mountSuspended(page, { route, global: { stubs: pageStubs } })
  await flushPromises()
  return wrapper
}

async function clickRefresh(wrapper: Awaited<ReturnType<typeof mountPage>>) {
  const button = () => wrapper.find('button[aria-label="Refresh"]')
  await vi.waitFor(() => expect(button().attributes('disabled')).toBeUndefined())
  await button().trigger('click')
  await flushPromises()
}

describe('the single-read pages', () => {
  it.each([
    ['Aggregation', AggregationPage, '/aggregation', '/stats/aggregations'],
    ['Configuration', ConfigurationPage, '/configuration', '/configuration'],
    ['Patch Coverage', PatchCoveragePage, '/patch-coverage', '/patch-coverage'],
    ['Database', DatabasePage, '/database', '/db/tables'],
    ['Health', HealthPage, '/health', '/pipeline-health'],
    ['Data Quality', DataQualityPage, '/data-quality', '/data-quality/incomplete-matches/counts'],
  ] as const)('%s mounts in its frame and re-reads on refresh', async (title, page, route, path) => {
    const wrapper = await mountPage(page, route)
    expect(wrapper.text()).toContain(title)
    await vi.waitFor(() => expect(readsOf(path).length).toBeGreaterThan(0))
    const before = readsOf(path).length
    await clickRefresh(wrapper)
    await vi.waitFor(() => expect(readsOf(path).length).toBeGreaterThan(before))
  })

  it('Analytics shows no refresh button: it reads nothing of its own', async () => {
    const wrapper = await mountPage(AnalyticsPage, '/analytics')
    expect(wrapper.text()).toContain('Analytics')
    expect(wrapper.find('button[aria-label="Refresh"]').exists()).toBe(false)
  })
})

describe('the Desktop app page', () => {
  it('draws the window\'s cards and re-reads when the window moves', async () => {
    const wrapper = await mountPage(DesktopPage, '/desktop')
    await vi.waitFor(() => expect(wrapper.text()).toContain('25 installs active in the window'))
    expect(wrapper.text()).toContain('12 macOS · 30 Windows')
    expect(wrapper.text()).toContain('1h 40m')
    await emitModel(wrapper, 'USelect', 7, 'Window')
    await vi.waitFor(() => expect(readsOf('/desktop/usage').at(-1)?.query).toEqual({ windowDays: '7' }))
    const before = readsOf('/desktop/usage').length
    await clickRefresh(wrapper)
    expect(readsOf('/desktop/usage').length).toBeGreaterThan(before)
  })
})

describe('the Champions page', () => {
  it('ranks the champions by games and by mains, and re-reads on refresh', async () => {
    const wrapper = await mountPage(ChampionsPage, '/champions')
    await vi.waitFor(() => expect(readsOf('/stats/champions').length).toBeGreaterThan(0))
    await vi.waitFor(() => expect(wrapper.findAll('[data-plot]').length).toBeGreaterThan(0))
    const before = readsOf('/stats/champions').length
    await clickRefresh(wrapper)
    expect(readsOf('/stats/champions').length).toBeGreaterThan(before)
  })

  it('says so when the name search matches no champion', async () => {
    const wrapper = await mountPage(ChampionsPage, '/champions?search=zzz')
    await vi.waitFor(() => expect(wrapper.text()).toContain('No champions match these filters.'))
  })
})
