import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, defineComponent, h, ref } from 'vue'
import type { StaticItemData } from '#shared/types/static-data'
import OverlayNextItem from '../app/components/overlay/OverlayNextItem.vue'
import OverlayStarter from '../app/components/overlay/OverlayStarter.vue'
import { sampleGame } from '../app/utils/overlay-sample'
import { stubReactivity } from './nuxt-stubs'

const item = (id: number, tags: string[]): StaticItemData => ({ id, name: `Item ${id}`, iconUrl: '', totalGold: 50, tags })
const statics: Record<number, StaticItemData> = { 1055: item(1055, ['Lane']), 2003: item(2003, ['Consumable']) }

const GameTooltipItemIcon = defineComponent({
  props: { item: { type: Object, default: null } },
  setup: props => () => h('i', { 'data-item': props.item?.id ?? 'unknown' }),
})
const global = {
  stubs: { UIcon: true, AppMark: true, USkeleton: true, OverlayNextItemCard: true, GameBuildPath: true, GameBuildOrder: true },
  components: { GameTooltipItemIcon, OverlayStarter },
}

function mountPanel(gold: number, itemIds = [1055, 2003, 2003]) {
  vi.stubGlobal('useNextItemPanel', () => ({
    statics: ref(statics),
    order: ref([]),
    top: ref(null),
    remaining: ref(0),
    path: ref(null),
    state: ref('loading'),
    name: String,
    starter: computed(() => ({ itemIds, games: 0, pickRate: 0, winRate: 0 })),
    starterGold: ref(550),
    fromKit: ref(false),
  }))
  return mount(OverlayNextItem, { props: { game: { ...sampleGame(), gold } }, global })
}

beforeEach(() => stubReactivity())
afterEach(() => vi.unstubAllGlobals())

describe('the starter on the overlay', () => {
  it('draws one icon per item to buy, as many times as it is bought, and no names', () => {
    const wrapper = mountPanel(550)
    expect(wrapper.findAll('[data-item]').map(icon => icon.attributes('data-item'))).toEqual(['1055', '2003', '2003'])
    expect(wrapper.text()).not.toContain('Item')
  })

  it('puts the potions after what the basket is about', () => {
    expect(mountPanel(550, [2003, 2003, 1055]).findAll('[data-item]').map(icon => icon.attributes('data-item'))).toEqual(['1055', '2003', '2003'])
  })

  it('says it can be bought once the gold covers the whole basket, and what is missing before', () => {
    expect(mountPanel(550).text()).toContain('Can buy now')
    const short = mountPanel(500).text()
    expect(short).toContain('50 to go')
    expect(short).not.toContain('Can buy now')
  })

  it('keeps the place of an item the static data does not know', () => {
    expect(mountPanel(550, [1055, 999999]).findAll('[data-item]')).toHaveLength(2)
  })
})
