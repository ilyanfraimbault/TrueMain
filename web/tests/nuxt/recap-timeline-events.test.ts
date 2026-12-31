import type { Moment } from '#common/utils/recording-moments'
import type { RecapTurningPoint } from '#common/utils/recording-curve'
import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed } from 'vue'
import RecapTimelineEvents from '#common/components/recap/RecapTimelineEvents.vue'
import RecapTimelineTooltip from '#common/components/recap/RecapTimelineTooltip.vue'
import { momentCast, momentSide } from '#common/utils/recording-moments'
import { clusterEvents } from '#common/utils/recording-timeline'

// A row of events and their tooltip outside Nuxt: auto-imports stubbed as globals, the glyph as a plain element.
const global = { stubs: { RecapMomentIcon: { props: ['kind'], template: '<i class="glyph" :data-kind="kind" />' } } }

const moment = (kind: Moment['kind'], videoMs: number, extra: Partial<Moment> = {}): Moment =>
  ({ kind, videoMs, endVideoMs: videoMs, kills: kind === 'kill' ? 1 : 0, ally: null, killerId: null, victimIds: [], dragon: null, ...extra })
const clustersOf = (moments: Moment[], gapMs: number) =>
  clusterEvents(moments.map(entry => ({ videoMs: entry.videoMs, side: momentSide(entry), moment: entry, swing: null })), gapMs)

const NAMES: Record<number, string> = { 103: 'Ahri', 238: 'Zed', 99: 'Lux' }
const cast = momentCast(103, { champions: [{ participantId: 3, championId: 103 }, { participantId: 7, championId: 238 }, { participantId: 8, championId: 99 }] })
const view = { startMs: 0, spanMs: 100_000 }

const champion = (id: number) => ({ name: NAMES[id] ?? String(id), portrait: `https://cdn/${NAMES[id]}.png` })

beforeEach(() => {
  vi.stubGlobal('computed', computed)
})

afterEach(() => vi.unstubAllGlobals())

const clusters = clustersOf([
  moment('kill', 40_000, { kills: 2, victimIds: [7, 8] }),
  moment('death', 41_000, { killerId: 7 }),
  moment('dragon', 70_000, { ally: false, dragon: 'ocean' }),
  moment('assist', 90_000),
], 2_000)

describe('RecapTimelineEvents', () => {
  const mountRow = () => mount(RecapTimelineEvents, { props: { clusters, view, hovered: null, top: () => 42 }, global })

  it('draws a dot per cluster in the colour of the side it went, split when both', () => {
    const dots = mountRow().findAll('button')

    expect(dots).toHaveLength(3)
    expect(dots[0]!.classes().join(' ')).toContain('linear-gradient')
    expect(dots[0]!.attributes('aria-label')).toBe('Double kill at 0:40, Death at 0:41')
    expect(dots[0]!.attributes('style')).toContain('top: 42px')
    expect(dots[1]!.classes()).toContain('bg-enemy')
    expect(dots[2]!.classes()).toContain('bg-ally')
  })

  it('seeks to a dot\'s first event on a click', async () => {
    const wrapper = mountRow()
    await wrapper.findAll('button')[0]!.trigger('click')

    expect(wrapper.emitted('jump')?.[0]?.[0]).toMatchObject({ videoMs: 40_000, moment: { kind: 'kill' } })
  })
})

describe('RecapTimelineTooltip', () => {
  const mountTooltip = (cluster: typeof clusters[number], who = cast) =>
    mount(RecapTimelineTooltip, { props: { cluster, view, cast: who, champion }, global })

  it('lists who killed whom', () => {
    const tooltip = mountTooltip(clusters[0]!)

    expect(tooltip.text()).toContain('Double kill')
    expect(tooltip.text()).toContain('Death')
    // The kill: Ahri over Zed and Lux; the death: Zed over Ahri.
    expect(tooltip.findAll('img').map(img => img.attributes('alt'))).toEqual(['Ahri', 'Zed', 'Lux', 'Zed', 'Ahri'])
    expect(tooltip.text()).not.toContain('win chance')
  })

  it('draws an objective with the game\'s minimap icon and its drake\'s element', () => {
    const tooltip = mountTooltip(clusters[1]!)

    expect(tooltip.text()).toContain('Enemy Ocean Drake')
    expect(tooltip.get('img').attributes('src')).toMatch(/\/dragon_ocean\.png$/)
  })

  it('names a turning point between other players and what it moved', () => {
    const swing: RecapTurningPoint = { label: 'Enemy Zed killed Lux', ours: false, delta: -0.12, gold: 300, gameMs: 30_000, videoMs: 50_000, icon: 'kill', killerId: 7, victimId: 8 }
    const tooltip = mountTooltip(clusterEvents([{ videoMs: 50_000, side: 'enemy', moment: null, swing }], 0)[0]!)

    expect(tooltip.findAll('img').map(img => img.attributes('alt'))).toEqual(['Zed', 'Lux'])
    expect(tooltip.text()).toContain('Enemy Zed killed Lux')
    expect(tooltip.text()).toMatch(/12 pts win chance/)
    expect(tooltip.text()).toContain('0:50')
  })

  it('falls back to the glyph when no champion can be named, and stays inside the track', () => {
    const tooltip = mountTooltip(clustersOf([moment('assist', 95_000, { killerId: 4, victimIds: [9] })], 0)[0]!, momentCast(null, null))

    expect(tooltip.findAll('img')).toHaveLength(0)
    expect(tooltip.get('.glyph').attributes('data-kind')).toBe('assist')
    expect(tooltip.attributes('style')).toContain('translateX(-95%)')
    expect(mountTooltip(clustersOf([moment('kill', 2_000)], 0)[0]!).attributes('style')).toContain('translateX(-2%)')
  })
})
