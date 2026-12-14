import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { defineComponent, h, nextTick, type Component } from 'vue'
import { MatchHistoryList, MatchRow, MatchRowTeams, UApp } from '#components'
import type { MatchSummaryParticipantReadModel, MatchSummaryReadModel } from '#shared/contract/api'
import type { ChampionStaticListItem, RuneTreeResponse } from '#shared/types/static-data'

// The match row on a diet: its ten composition icons are plain <img>s
// on the canonical URL with the skeleton as their own background, the champion
// lookup is built once by the list, and a row off screen is skipped by the
// browser (`content-visibility: auto`) without losing its accordion.

const icon = (name: string) => `https://ddragon.leagueoflegends.com/cdn/16.20.1/img/champion/${name}.png`
const champions: ChampionStaticListItem[] = [
  { championId: 86, name: 'Garen', iconUrl: icon('Garen') },
  { championId: 64, name: 'Lee Sin', iconUrl: icon('LeeSin') },
  { championId: 103, name: 'Ahri', iconUrl: icon('Ahri') },
]
const championById = new Map(champions.map(c => [c.championId, c]))

function participant(championId: number, teamId: number, position: string | null): MatchSummaryParticipantReadModel {
  return { championId, teamId, position, gameName: null, tagLine: null }
}

const participants = [
  participant(64, 200, 'JUNGLE'),
  participant(86, 100, 'TOP'),
  participant(103, 200, 'MIDDLE'),
  // Unknown to the static list.
  participant(9999, 100, 'JUNGLE'),
]

function match(matchId: string): MatchSummaryReadModel {
  return {
    matchId,
    isTruncated: false,
    queueId: 420,
    gameMode: 'CLASSIC',
    gameStartTimeUtc: '2026-10-18T20:00:00Z',
    gameDurationSeconds: 1800,
    self: {
      championId: 86,
      championLevel: 16,
      summoner1Id: 4,
      summoner2Id: 12,
      primaryStyleId: 8000,
      subStyleId: 8400,
      keystoneId: 8010,
      kills: 7,
      deaths: 2,
      assists: 5,
      cs: 210,
      killParticipation: 0.5,
      items: [0, 0, 0, 0, 0, 0],
      trinketItemId: 0,
      roleBoundItemId: 0,
      teamId: 100,
      position: 'TOP',
      win: true,
      lpDelta: 18,
      performanceScore: 61,
      placement: 2,
    } as MatchSummaryReadModel['self'],
    participants,
  }
}

const runeTree: RuneTreeResponse = { styles: [{ id: 8000 }] as unknown as RuneTreeResponse['styles'], perks: {}, perkStyles: {}, shardSlots: [] }
// The loadout's icon tooltips need the provider `UApp` sets up, as `app.vue` does.
function mountInApp(component: Component, props: Record<string, unknown>) {
  return mountSuspended(defineComponent({ setup: () => () => h(UApp, null, () => h(component, props)) }))
}

const items = { 1001: { id: 1001 } } as unknown as Record<number, never>
const summonerSpells = { 4: { id: 4 } } as unknown as Record<number, never>

describe('MatchRowTeams', () => {
  it('draws the player\'s team over the enemy\'s, in lane order, as plain canonical <img>s', async () => {
    const wrapper = await mountSuspended(MatchRowTeams, { props: { participants, selfTeamId: 100, championById } })

    const imgs = wrapper.findAll('img')
    expect(imgs.map(img => img.attributes('alt'))).toEqual(['Garen · Top', 'Lee Sin · Jungle', 'Ahri · Middle'])
    for (const img of imgs) {
      expect(img.attributes('src')).toContain('/_ipx/')
      expect(img.attributes('src')).toContain('f_webp')
      expect(img.attributes('srcset')).toBeUndefined()
      expect(img.classes()).toContain('img-skeleton')
    }
  })

  it('takes the skeleton off once the picture has loaded', async () => {
    const wrapper = await mountSuspended(MatchRowTeams, { props: { participants, selfTeamId: 100, championById } })

    const img = wrapper.find('img')
    await img.trigger('load')
    expect(img.classes()).not.toContain('img-skeleton')
  })

  it('draws the hollow box for a champion the static list does not know', async () => {
    const wrapper = await mountSuspended(MatchRowTeams, { props: { participants, selfTeamId: 100, championById } })

    const unknown = wrapper.find('span[title="Champion 9999 · Jungle"]')
    expect(unknown.exists()).toBe(true)
    expect(unknown.find('.sr-only').text()).toBe('Champion 9999 · Jungle')
    expect(unknown.classes()).toContain('ring-1')
    expect(unknown.classes()).not.toContain('animate-pulse')
  })
})

describe('MatchRow', () => {
  const props = { match: match('EUW1_1'), champions, items, summonerSpells, runeTree }

  it('draws a game past match retention with nothing to open and no CS', async () => {
    const wrapper = await mountInApp(MatchRow, {
      ...props,
      match: { ...match('EUW1_2'), isTruncated: true },
      nameTag: 'Vexsmith-2104',
    })

    expect(wrapper.find('[aria-expanded]').exists()).toBe(false)
    expect(wrapper.text()).not.toContain('CS/m')
  })

  it('draws the result edge only on a row too narrow for the Victory/Defeat label (#2721)', async () => {
    const wrapper = await mountInApp(MatchRow, props)

    const edge = wrapper.find('.bg-result-win')
    expect(edge.exists()).toBe(true)
    expect(edge.classes()).toContain('@[39rem]:hidden')
    // The label it stands in for shows from the same container tier.
    const label = wrapper.findAll('.\\@\\[39rem\\]\\:block')
    expect(label.some(el => el.text().includes('Victory'))).toBe(true)
  })

  it('is skipped off screen, keeping the last height it rendered', async () => {
    const wrapper = await mountInApp(MatchRow, props)

    const row = wrapper.find('article')
    expect(row.classes()).toContain('[content-visibility:auto]')
    expect(row.classes()).toContain('[contain-intrinsic-block-size:auto_54px]')
    expect(row.attributes('aria-label')).toBe('Victory as Garen, 7/2/5')
  })

  it('reads the champions through the lookup its host built', async () => {
    const renamed = new Map(championById).set(86, { championId: 86, name: 'Hosted Garen', iconUrl: icon('Garen') })
    const wrapper = await mountInApp(MatchRow, { ...props, championById: renamed })

    expect(wrapper.find('article').attributes('aria-label')).toBe('Victory as Hosted Garen, 7/2/5')
  })

  it('stays an accordion: the row toggles from the keyboard', async () => {
    const wrapper = await mountInApp(MatchRow, { ...props, nameTag: 'Vexsmith-2104' })

    const toggle = wrapper.find('[role="button"]')
    expect(toggle.attributes('tabindex')).toBe('0')
    expect(toggle.attributes('aria-expanded')).toBe('false')
    await toggle.trigger('keydown', { key: 'Enter' })
    expect(toggle.attributes('aria-expanded')).toBe('true')
  })

  it('names the toggle by the game and points it at its panel', async () => {
    const wrapper = await mountInApp(MatchRow, { ...props, nameTag: 'Vexsmith-2104' })

    const toggle = wrapper.get('[role="button"]')
    expect(toggle.attributes('aria-label')).toBe('Game details: Victory as Garen, 7/2/5')
    const panelId = toggle.attributes('aria-controls')
    expect(panelId).toBeTruthy()
    expect(wrapper.find(`[id="${panelId}"]`).exists()).toBe(true)
  })
})

describe('MatchRowPerformance', () => {
  const props = { match: match('EUW1_1'), champions, items, summonerSpells, runeTree }
  const crowned = (flag: 'isMvp' | 'isAce') => ({ ...match('EUW1_3'), self: { ...match('EUW1_3').self, [flag]: true } })

  it('labels the score "Perf" from the row\'s @[39rem] tier only (#2726)', async () => {
    const wrapper = await mountInApp(MatchRow, props)

    const perf = wrapper.get('[data-testid="match-perf"]')
    expect(perf.attributes('aria-label')).toBe('Performance score 61 out of 100')
    const label = perf.get('.stat-label')
    expect(label.text()).toBe('Perf')
    expect(label.classes()).toEqual(expect.arrayContaining(['hidden', '@[39rem]:block']))
    expect(perf.text()).toContain('61')
  })

  it('shows the crown alone on an MVP game, the rosette on an ACE', async () => {
    const mvp = await mountInApp(MatchRow, { ...props, match: crowned('isMvp') })
    const perf = mvp.get('[data-testid="match-perf"]')
    expect(perf.attributes('aria-label')).toBe('MVP, performance score 61 out of 100')
    expect(perf.find('.stat-label').exists()).toBe(false)
    expect(perf.find('.text-gold').exists()).toBe(true)

    const ace = await mountInApp(MatchRow, { ...props, match: crowned('isAce') })
    expect(ace.get('[data-testid="match-perf"]').attributes('aria-label')).toBe('ACE, performance score 61 out of 100')
  })

  it('opens its explanation on a tap without toggling the row; a mouse click still does', async () => {
    const wrapper = await mountInApp(MatchRow, { ...props, nameTag: 'Vexsmith-2104' })

    const toggle = wrapper.get('[role="button"]')
    const perf = wrapper.get('[data-testid="match-perf"]')
    // The row is the control: no second Tab stop inside it.
    expect(perf.attributes('tabindex')).toBeUndefined()

    // A browser's click is a PointerEvent naming the pointer that made it.
    const click = async (pointerType: string) => {
      perf.element.dispatchEvent(new PointerEvent('click', { pointerType, bubbles: true }))
      await nextTick()
    }
    await click('touch')
    await click('pen')
    expect(toggle.attributes('aria-expanded')).toBe('false')

    await click('mouse')
    expect(toggle.attributes('aria-expanded')).toBe('true')
  })

  it('is a Tab stop on a row that is not itself the toggle', async () => {
    const wrapper = await mountInApp(MatchRow, props)

    expect(wrapper.get('[data-testid="match-perf"]').attributes('tabindex')).toBe('0')
  })
})

describe('MatchHistoryList', () => {
  it('draws one row per game, the composition icons from its own champion lookup', async () => {
    const wrapper = await mountInApp(MatchHistoryList, {
      matches: [match('EUW1_1'), match('EUW1_2')],
      loading: false,
      total: 2,
      pageSize: 20,
      page: 1,
      champions,
      items,
      summonerSpells,
      runeTree,
    })

    const rows = wrapper.findAll('article')
    expect(rows).toHaveLength(2)
    expect(rows[0]!.attributes('aria-label')).toBe('Victory as Garen, 7/2/5')
    expect(rows[0]!.findAll('img[alt="Ahri · Middle"]')).toHaveLength(1)
  })
})
