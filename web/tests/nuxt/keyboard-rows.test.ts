import { mockNuxtImport, mountSuspended } from '@nuxt/test-utils/runtime'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { ChampionDirectoryTable, HomeTierlistPanel, HomeTruemainsPanel, LeaderboardTruemainsTable, UApp } from '#components'
import type { ChampionOverviewRowReadModel, ChampionSummaryReadModel, LeaderboardRowReadModel } from '#shared/contract/api'
import type { ChampionStaticListItem } from '#shared/types/static-data'

/**
 * #2729: a list row's destination is the real link on its name, the row itself
 * is not a Tab stop, a click elsewhere on the row follows that link, and the
 * home teasers' row links read as one sentence with their column names.
 */

const { navigate } = vi.hoisted(() => ({ navigate: vi.fn() }))
mockNuxtImport('navigateTo', () => navigate)

beforeEach(() => navigate.mockReset())

// The rank emblem's tooltip needs the provider `UApp` sets up for the whole site.
function inApp(component: object, props: Record<string, unknown>) {
  return mountSuspended(defineComponent({ setup: () => () => h(UApp, null, () => h(component, props)) }))
}

const ahri = { id: 103, key: 'Ahri', name: 'Ahri', iconUrl: '' } as unknown as ChampionStaticListItem
const championsById = new Map([[103, ahri]])

const directoryRow = {
  championId: 103,
  name: 'Ahri',
  iconUrl: '',
  position: 'MIDDLE',
  tier: 'S',
  tierScore: 1,
  games: 4000,
  wins: 2100,
  winRate: 0.525,
  shrunkWinRate: 0.52,
  pickRate: 0.08,
  lanePlayRate: 0.9,
  trueMainCount: 3,
  banRate: 0.1,
  patchVersion: '16.24',
  lastUpdatedAtUtc: '2026-12-01T00:00:00Z',
  topBuild: null,
} as unknown as ChampionSummaryReadModel & { name: string, iconUrl: string }

const leaderboardRow = {
  rank: 1,
  identity: { gameName: 'Player', tagLine: 'EUW', profileIconId: 0, platformId: 'EUW1' },
  region: 'euw',
  ranked: { tier: 'CHALLENGER', division: 'I', leaguePoints: 1204, score: 0 },
  stats: { games: 300, wins: 170, losses: 130, winRate: 0.567, kda: 3.1 },
  topChampions: [],
  positions: null,
  dedication: null,
  persona: null,
} as unknown as LeaderboardRowReadModel

describe('ChampionDirectoryTable', () => {
  const mount = () => mountSuspended(ChampionDirectoryTable, {
    props: {
      rows: [directoryRow],
      offset: 0,
      order: { sort: 'pickRate', order: 'desc' },
      loading: false,
      skeletonRows: 0,
      destination: () => '/champions/ahri?position=MIDDLE',
      runeTree: null,
      itemsMap: null,
    },
  })

  it('links the champion name, labelled with its lane, and keeps the row out of the Tab order', async () => {
    const wrapper = await mount()
    const row = wrapper.find('tbody tr')
    expect(row.attributes('tabindex')).toBeUndefined()
    const link = row.find('a[data-row-link]')
    expect(link.attributes('href')).toBe('/champions/ahri?position=MIDDLE')
    expect(link.attributes('aria-label')).toBe('Ahri, Middle')
  })

  it('follows the name link on a click elsewhere on the row', async () => {
    const wrapper = await mount()
    await wrapper.findAll('tbody td').at(-1)!.trigger('click')
    expect(navigate).toHaveBeenCalledWith('/champions/ahri?position=MIDDLE', undefined)
  })
})

describe('LeaderboardTruemainsTable', () => {
  it('makes the identity the row\'s named link and opens it on a row click', async () => {
    const wrapper = await inApp(LeaderboardTruemainsTable, { rows: [leaderboardRow], sort: 'rank', loading: false, championsById, runeTree: null, itemsMap: {}, patch: null })
    const row = wrapper.find('tbody tr')
    expect(row.attributes('tabindex')).toBeUndefined()
    const link = row.find('a[data-row-link]')
    expect(link.attributes('aria-label')).toBe('Open Player#EUW\'s profile')
    expect(link.attributes('tabindex')).toBeUndefined()

    await wrapper.findAll('tbody td')[0]!.trigger('click', { ctrlKey: true })
    expect(navigate).toHaveBeenCalledWith(link.attributes('href'), { open: { target: '_blank' } })
  })
})

describe('home teasers', () => {
  it('labels a tier list row with its column names', async () => {
    const topRows = [{ championId: 103, position: 'MIDDLE', tier: 'S', games: 4000, winRate: 0.525, pickRate: 0.08, banRate: 0.1 }] as unknown as ChampionOverviewRowReadModel[]
    const wrapper = await mountSuspended(HomeTierlistPanel, { props: { topRows, championsById } })
    expect(wrapper.find('li a').attributes('aria-label')).toBe('1. Ahri, Middle, tier S, win rate 53%, pick rate 8%')
  })

  it('labels a truemains row with the full rank', async () => {
    const wrapper = await inApp(HomeTruemainsPanel, { rows: [leaderboardRow], championsById, initialLoading: false, patch: null })
    expect(wrapper.find('li a').attributes('aria-label')).toBe('1. Player#EUW, Challenger · 1,204 LP, 170 wins 130 losses, win rate 57%')
  })
})
