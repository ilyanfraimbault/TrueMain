import { mountSuspended } from '@nuxt/test-utils/runtime'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import {
  DesktopLandingDraftDemo,
  DesktopLandingGameScreen,
  DesktopLandingInGame,
  DesktopLandingOverlayPanel,
  DesktopLandingRecapDemo,
} from '#components'
import type { StaticItemData } from '#shared/types/static-data'
import { sampleWinProbability } from '~/utils/desktop-landing-sample'

// `/download`'s scenes, drawn with the app's own components. Each is
// server-rendered — and drawn for a visitor who asked for less motion — in its
// final state, so these pin that state: the values the app's own overlay sample
// produces, every panel on, the clip saved, Ahri locked in.

const item = (id: number, name: string): StaticItemData => ({ name, iconUrl: `/item/${id}.png`, totalGold: 0, tags: [] } as unknown as StaticItemData)

/** The sample's items: the next one, its path, the build row. */
const ITEMS: Record<number, StaticItemData> = Object.fromEntries(([
  [3031, 'Infinity Edge'],
  [1018, 'Cloak of Agility'],
  [1038, 'B. F. Sword'],
  [1037, 'Pickaxe'],
  [6672, 'Kraken Slayer'],
  [3006, 'Berserker\'s Greaves'],
  [3036, 'Lord Dominik\'s Regards'],
  [3072, 'Bloodthirster'],
  [3026, 'Guardian Angel'],
] as const).map(([id, name]) => [id, item(id, name)]))

const PATCH = '16.20.1'

/** The scenes only play once a viewport says they are on screen; without one they stay in their final state. */
beforeEach(() => {
  vi.stubGlobal('IntersectionObserver', undefined)
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('LandingOverlayPanel', () => {
  it('shows the next item of the sample with the gold it still needs', async () => {
    const wrapper = await mountSuspended(DesktopLandingOverlayPanel, { props: { panel: 'next-item', patch: PATCH, items: ITEMS } })

    expect(wrapper.text()).toContain('Infinity Edge')
    expect(wrapper.text()).toMatch(/1[,\u202F\u00A0 ]?400 to go/)
    expect(wrapper.find('img').attributes('src')).toContain('3031.png')
    expect(wrapper.find('img').attributes('alt')).toBe('Infinity Edge')
    expect(wrapper.attributes('style')).toContain('width: 232px')
  })

  it('walks the build path: the held part checked, the one the gold buys ringed with its price, the rest later', async () => {
    const wrapper = await mountSuspended(DesktopLandingOverlayPanel, { props: { panel: 'next-item', patch: PATCH, items: ITEMS } })

    const tiles = wrapper.findAll('ol[aria-label="Build path"] > li > [aria-label]')
    expect(tiles.map(tile => tile.attributes('aria-label'))).toEqual(['Cloak of Agility: held', 'B. F. Sword: buy now', 'Pickaxe: later'])
    expect(tiles[0]!.find('.grayscale').exists()).toBe(true)
    expect(tiles[1]!.find('.ring-primary').exists()).toBe(true)
    expect(tiles[1]!.text()).toBe('1300')
    expect(tiles[2]!.text()).toBe('875')
  })

  it('draws the build row under it: done dimmed, the next one ringed, the rest to come', async () => {
    const wrapper = await mountSuspended(DesktopLandingOverlayPanel, { props: { panel: 'next-item', patch: PATCH, items: ITEMS } })

    const row = wrapper.findAll('ol[aria-label="Build order"] > li')
    expect(row.map(step => step.find('img').attributes('alt'))).toEqual(['Kraken Slayer', 'Berserker\'s Greaves', 'Infinity Edge', 'Lord Dominik\'s Regards', 'Bloodthirster', 'Guardian Angel'])
    expect(row[0]!.find('.grayscale').exists()).toBe(true)
    expect(row[2]!.attributes('aria-current')).toBe('step')
    expect(row[2]!.find('.ring-primary').exists()).toBe(true)
    expect(row[3]!.find('.opacity-80').exists()).toBe(true)
  })

  it('names the item before the item map is read, and draws an empty slot for its icon', async () => {
    const wrapper = await mountSuspended(DesktopLandingOverlayPanel, { props: { panel: 'next-item', patch: null, items: null } })

    expect(wrapper.text()).toContain('Infinity Edge')
    expect(wrapper.find('img').exists()).toBe(false)
  })

  it('splits the win probability the shared model gives the sample', async () => {
    const wrapper = await mountSuspended(DesktopLandingOverlayPanel, { props: { panel: 'win-probability', patch: PATCH, items: null } })
    const ours = Math.round(sampleWinProbability() * 100)

    expect(ours).toBeGreaterThan(50)
    expect(wrapper.text()).toContain(`${ours}%`)
    expect(wrapper.text()).toContain(`${100 - ours}%`)
  })

  it('draws the pace of the frame\'s 13th minute against the Diamond median', async () => {
    const wrapper = await mountSuspended(DesktopLandingOverlayPanel, { props: { panel: 'pace', patch: PATCH, items: null } })

    expect(wrapper.text()).toContain('7.6')
    expect(wrapper.text()).toContain('Diamond 7.1')
    expect(wrapper.text()).toContain('440')
    expect(wrapper.text()).toContain('Diamond 432')
    expect(wrapper.findAll('polyline')).toHaveLength(2)
    // The curve ends on a dot, as OverlayStats draws it.
    expect(wrapper.findAll('circle')).toHaveLength(1)
  })
})

describe('the objectives panel', () => {
  it('counts the camps down from the sample clock, Baron waiting on the Herald, the soul race under them', async () => {
    const wrapper = await mountSuspended(DesktopLandingOverlayPanel, { props: { panel: 'objectives', patch: PATCH, items: null } })

    const pills = wrapper.findAll('li')
    expect(pills.map(pill => pill.attributes('data-objective'))).toEqual(['dragon', 'herald', 'baron'])
    expect(pills.map(pill => pill.attributes('data-status'))).toEqual(['countdown', 'countdown', 'waiting'])
    expect(pills.map(pill => pill.text())).toEqual(['2:37', '1:37', '6:37'])
    expect(pills[2]!.find('img').classes()).toContain('grayscale')
    const race = wrapper.find('[data-soul-race]')
    expect(race.findAll('[data-side="blue"] img').map(img => img.attributes('alt'))).toEqual(['cloud'])
    expect(race.findAll('[data-side="red"] img').map(img => img.attributes('alt'))).toEqual(['infernal'])
    expect(race.find('[data-next]').attributes('alt')).toBe('Infernal')
  })
})

describe('LandingGameScreen', () => {
  it('turns on only the panels it is given', async () => {
    const wrapper = await mountSuspended(DesktopLandingGameScreen, {
      props: { shown: ['win-probability'], patch: PATCH, items: ITEMS },
    })

    expect(wrapper.findAll('.landing-panel')).toHaveLength(4)
    expect(wrapper.findAll('.landing-panel.is-on')).toHaveLength(1)

    await wrapper.setProps({ shown: ['win-probability', 'objectives'] })
    expect(wrapper.findAll('.landing-panel.is-on')).toHaveLength(2)
  })
})

describe('LandingInGame', () => {
  it('lists the four panels and draws them all when the steps cannot drive the screen', async () => {
    const wrapper = await mountSuspended(DesktopLandingInGame, { props: { patch: PATCH, items: ITEMS } })

    expect(wrapper.findAll('h3')).toHaveLength(4)
    expect(wrapper.text()).toContain('What to buy next')
    expect(wrapper.text()).toContain('Objective timers')
    expect(wrapper.findAll('.landing-panel.is-on')).toHaveLength(4)
  })

  it('keeps following the steps on a wide screen when the visitor asked for less motion (#2707)', async () => {
    // Every query matches: a wide screen, and reduced motion on.
    vi.stubGlobal('matchMedia', () => ({ matches: true, addEventListener() {}, removeEventListener() {} }))
    const wrapper = await mountSuspended(DesktopLandingInGame, { props: { patch: PATCH, items: ITEMS } })
    await nextTick()

    // The steps drive the screen: all but the one drawn are dimmed, by colour
    // rather than opacity, so their copy stays AA on the page (#2758).
    expect(wrapper.findAll('h3.text-muted')).toHaveLength(3)
    expect(wrapper.findAll('h3.text-highlighted')).toHaveLength(1)
    expect(wrapper.findAll('li p.text-dimmed.leading-relaxed')).toHaveLength(3)
    expect(wrapper.find('li[class*="opacity"]').exists()).toBe(false)
  })
})

describe('LandingDraftDemo', () => {
  it('ends on Ahri locked in, both teams and the lane duel drawn, the button spent', async () => {
    const wrapper = await mountSuspended(DesktopLandingDraftDemo, { props: { patch: PATCH } })

    expect(wrapper.text()).toContain('Locked in')
    expect(wrapper.text()).toContain('vs')
    expect(wrapper.text()).not.toContain('Runes')
    expect(wrapper.findAll('.landing-rise.is-on')).toHaveLength(8)
    // The app's one commit button, spent once she is in.
    const lock = wrapper.findAll('button').find(button => button.text() === 'Lock in')
    expect(lock?.attributes('disabled')).toBeDefined()
    // The pick cards carry no figure, nor the duel a win rate: a sample has none to show.
    expect(wrapper.text()).not.toMatch(/\d+(\.\d+)?%/)
  })

  it('rings Ahri\'s card, and only hers, as the app rings the one it focuses', async () => {
    const wrapper = await mountSuspended(DesktopLandingDraftDemo, { props: { patch: PATCH } })

    const cards = wrapper.findAll('.landing-rise > *')
    expect(cards).toHaveLength(8)
    expect(cards.map(card => card.find('.ring-2.ring-primary').exists())).toEqual([true, false, false, false, false, false, false, false])
  })

  it('draws no champion icon until the patch is known', async () => {
    const wrapper = await mountSuspended(DesktopLandingDraftDemo, { props: { patch: null } })

    expect(wrapper.findAll('img').filter(img => img.attributes('src')?.includes('champion/') && !img.attributes('src')?.includes('loading/'))).toHaveLength(0)
  })
})

describe('LandingRecapDemo', () => {
  it('ends on the triple kill saved among the saved clips', async () => {
    const wrapper = await mountSuspended(DesktopLandingRecapDemo, { props: { patch: '15.1.1' } })

    expect(wrapper.text()).toContain('Saved clips · 3')
    expect(wrapper.text()).toContain('Triple kill on Yone')
    expect(wrapper.text()).toContain('13:23 / 31:40')
    // Once saved, the range being cut is gone from the side panel.
    expect(wrapper.find('input[aria-label="Clip name"]').exists()).toBe(false)
    expect(wrapper.text()).not.toContain('12:48 → 13:33')
    expect(wrapper.findAll('img').some(img => img.attributes('src')?.includes('/desktop/game.webp'))).toBe(true)
    expect(wrapper.text()).toContain('Yone · Victory')
  })

  it('opens the triple kill\'s tooltip: who killed whom, and the drake beside it (#2171)', async () => {
    // A track as wide as the page's, so the dots within a dot's width of the triple kill gather into its tooltip.
    vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockReturnValue(DOMRect.fromRect({ width: 800, height: 120 }))
    const wrapper = await mountSuspended(DesktopLandingRecapDemo, { props: { patch: '15.1.1' } })
    const sources = wrapper.findAll('img').map(img => img.attributes('src') ?? '')

    expect(wrapper.text()).toContain('Triple kill13:15')
    expect(wrapper.text()).toContain('Infernal Drake13:35')
    for (const champion of ['Yone', 'Orianna', 'Ezreal', 'Nautilus']) expect(sources.some(src => src.includes(`/${champion}.png`))).toBe(true)
    expect(sources.some(src => src.includes('/dragon_infernal.png'))).toBe(true)
  })
})

/** An observer the test drives: every scene on screen at once, motion allowed. */
class OnScreenObserver {
  constructor(readonly callback: (entries: { isIntersecting: boolean }[]) => void) {}
  observe() {
    this.callback([{ isIntersecting: true }])
  }

  disconnect() {}
}

describe('the scenes, playing', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    vi.stubGlobal('IntersectionObserver', OnScreenObserver)
    vi.stubGlobal('matchMedia', () => ({ matches: false, addEventListener() {}, removeEventListener() {} }))
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('walks the draft from an empty podium to Ahri hovered from her card, then locked from the button under the podium', async () => {
    const wrapper = await mountSuspended(DesktopLandingDraftDemo, { props: { patch: PATCH } })
    await nextTick()
    const lock = () => wrapper.findAll('button').find(button => button.text() === 'Lock in')!
    const ahri = () => wrapper.find('.landing-rise > *')

    expect(wrapper.findAll('.landing-rise.is-on')).toHaveLength(0)
    expect(wrapper.text()).toContain('Your pick')
    expect(lock().attributes('disabled')).toBeDefined()

    // The picks (500 + 8 × 200 ms), then the pointer reaches Ahri's card.
    vi.advanceTimersByTime(2100)
    await nextTick()
    expect(wrapper.findAll('.landing-rise.is-on')).toHaveLength(8)
    expect(wrapper.find('.landing-pointer').classes()).not.toContain('opacity-0')
    expect(ahri().find('.ring-primary').exists()).toBe(false)

    // The click hovers her: her card focused, the button armed.
    vi.advanceTimersByTime(900)
    await nextTick()
    expect(ahri().find('.ring-2.ring-primary').exists()).toBe(true)
    expect(lock().attributes('disabled')).toBeUndefined()
    expect(wrapper.text()).not.toContain('Locked in')

    // The pointer goes to the button and locks her in, then steps aside.
    vi.advanceTimersByTime(450 + 900)
    await nextTick()
    expect(wrapper.text()).toContain('Locked in')
    expect(lock().attributes('disabled')).toBeDefined()
    vi.advanceTimersByTime(450)
    await nextTick()
    expect(wrapper.find('.landing-pointer').classes()).toContain('opacity-0')
  })

  it('takes the recap\'s playhead to the triple kill, cuts a range the app names, then saves it', async () => {
    const wrapper = await mountSuspended(DesktopLandingRecapDemo, { props: { patch: null } })
    await nextTick()

    expect(wrapper.text()).toContain('1:16 / 31:40')
    expect(wrapper.text()).toContain('Saved clips · 2')

    // The playhead travels (500 + 1400 ms), the range is dragged (900 ms), and the draft row shows its name.
    vi.advanceTimersByTime(500 + 1400 + 900)
    await nextTick()
    expect(wrapper.text()).toContain('13:23 / 31:40')
    expect((wrapper.find('input[aria-label="Clip name"]').element as HTMLInputElement).value).toBe('Triple kill on Yone')
    expect(wrapper.text()).toContain('12:48 → 13:33')

    vi.advanceTimersByTime(1400)
    await nextTick()
    expect(wrapper.text()).toContain('Saved clips · 3')
    expect(wrapper.text()).not.toContain('12:48 → 13:33')
  })
})
