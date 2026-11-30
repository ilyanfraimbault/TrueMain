import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import type { LibraryItem } from '../app/utils/recording-library'
import { bulkDeleteText, bulkPinText, rangeKeys, runEach, selectedItems, selectionKey } from '../app/utils/recording-selection'
import { useRecordingSelection } from '../app/composables/useRecordingSelection'
import RecordingsCard from '../app/components/recordings/RecordingsCard.vue'
import RecordingsSelectionBar from '../app/components/recordings/RecordingsSelectionBar.vue'

// The Recordings page's selection mode (#2698): several cards picked, then
// deleted together behind one confirmation.
function item(kind: LibraryItem['kind'], id: string, overrides: Partial<LibraryItem> = {}): LibraryItem {
  return {
    kind,
    id,
    gameId: 1,
    queueId: 420,
    championId: 103,
    win: true,
    kills: 9,
    deaths: 2,
    assists: 11,
    title: kind === 'clip' ? `Clip ${id}` : null,
    atMs: 0,
    durationMs: 10_000,
    pinned: false,
    status: 'ready',
    videoPath: `/videos/${id}.mp4`,
    thumbnailPath: null,
    sizeBytes: 1,
    video: { kind: 'local' },
    ...overrides,
  }
}

const stubs = {
  NuxtLink: { props: ['to'], template: '<a :href="to"><slot /></a>' },
  UButton: { props: ['label', 'disabled'], emits: ['click'], template: '<button class="u-button" :disabled="disabled" @click="$emit(\'click\')">{{ label }}</button>' },
  UDropdownMenu: { template: '<div class="menu"><slot /></div>' },
  UIcon: true,
  ChampionPortrait: true,
  RecordingsThumb: true,
  RecordingsPublish: true,
  RecordingsDeleteVideo: true,
  RecordingsConfirm: {
    props: ['open', 'title', 'description', 'confirmLabel'],
    emits: ['confirm', 'update:open'],
    template: '<div v-if="open" class="confirm"><p class="title">{{ title }}</p><button class="confirm-button" @click="$emit(\'confirm\')">{{ confirmLabel }}</button></div>',
  },
}

beforeEach(() => {
  vi.stubGlobal('computed', computed)
  vi.stubGlobal('ref', ref)
  vi.stubGlobal('onMounted', onMounted)
  vi.stubGlobal('onBeforeUnmount', onBeforeUnmount)
  vi.stubGlobal('useChampionStatics', () => ({ nameOf: () => 'Ahri' }))
  vi.stubGlobal('useRecordings', () => ({ library: ref(null) }))
  vi.stubGlobal('useClipPublish', () => ({ openVideo: vi.fn() }))
})

afterEach(() => vi.unstubAllGlobals())

describe('selection helpers', () => {
  it('keys clips and full games apart', () => {
    expect(selectionKey(item('clip', 'a'))).toBe('clip-a')
    expect(selectionKey(item('game', 'a'))).toBe('game-a')
  })

  it('counts only what is shown, in the page order', () => {
    const shown = [item('game', 'g'), item('clip', 'a'), item('clip', 'b')]
    const selected = new Set(['clip-b', 'game-g', 'clip-hidden'])
    expect(selectedItems(shown, selected).map(selectionKey)).toEqual(['game-g', 'clip-b'])
  })

  it('takes a Shift-click range in either direction, or the card alone without an anchor', () => {
    const order = ['a', 'b', 'c', 'd']
    expect(rangeKeys(order, 'b', 'd')).toEqual(['b', 'c', 'd'])
    expect(rangeKeys(order, 'd', 'a')).toEqual(['a', 'b', 'c', 'd'])
    expect(rangeKeys(order, null, 'c')).toEqual(['c'])
    expect(rangeKeys(order, 'gone', 'c')).toEqual(['c'])
    expect(rangeKeys(order, 'a', 'gone')).toEqual([])
  })

  it('words the confirmation for the kinds selected', () => {
    expect(bulkDeleteText([item('clip', 'a'), item('clip', 'b')])).toEqual({
      title: 'Delete 2 clips?',
      description: 'Their videos are removed from your disk. This cannot be undone.',
      label: 'Delete 2 items',
    })
    const mixed = bulkDeleteText([item('game', 'g'), item('clip', 'a', { video: { kind: 'youtube', url: 'https://youtu.be/x' } })])
    expect(mixed.title).toBe('Delete 1 full game and 1 clip?')
    expect(mixed.description).toContain('Clips saved from these games stay unless they are selected too.')
    expect(mixed.description).toContain('Clips published on YouTube stay on YouTube.')
  })
})

describe('bulkPinText', () => {
  it('pins until every card is pinned, worded for the kinds selected', () => {
    expect(bulkPinText([item('clip', 'a'), item('clip', 'b', { pinned: true })])).toEqual({ pin: true, label: 'Favourite' })
    expect(bulkPinText([item('clip', 'a', { pinned: true })])).toEqual({ pin: false, label: 'Unfavourite' })
    expect(bulkPinText([item('game', 'g')])).toEqual({ pin: true, label: 'Keep' })
    expect(bulkPinText([item('game', 'g', { pinned: true })])).toEqual({ pin: false, label: 'Stop keeping' })
    expect(bulkPinText([item('game', 'g'), item('clip', 'a')]).label).toBe('Favourite & keep')
    expect(bulkPinText([item('game', 'g', { pinned: true }), item('clip', 'a', { pinned: true })]).label).toBe('Unfavourite & release')
    expect(bulkPinText([]).pin).toBe(true)
  })
})

describe('RecordingsCard in selection mode', () => {
  it('opens and shows its menu outside selection mode', () => {
    const wrapper = mount(RecordingsCard, { props: { item: item('clip', 'a') }, global: { stubs } })
    expect(wrapper.find('a').attributes('href')).toBe('/recordings/clips/a')
    expect(wrapper.find('a').attributes('inert')).toBeUndefined()
    expect(wrapper.find('.menu').exists()).toBe(true)
    expect(wrapper.find('button[aria-pressed]').exists()).toBe(false)
  })

  it('becomes a toggle: the link is inert, the menu gone, Shift is passed on', async () => {
    const wrapper = mount(RecordingsCard, { props: { item: item('game', 'g'), selectable: true, selected: true }, global: { stubs } })
    expect(wrapper.find('a').attributes('inert')).toBeDefined()
    expect(wrapper.find('.menu').exists()).toBe(false)

    const toggle = wrapper.get('button[aria-pressed]')
    expect(toggle.attributes('aria-pressed')).toBe('true')
    await toggle.trigger('click')
    await toggle.trigger('click', { shiftKey: true })
    expect(wrapper.emitted('toggle')).toEqual([[false], [true]])
  })
})

describe('RecordingsSelectionBar', () => {
  const picked = [item('clip', 'a'), item('game', 'g')]

  it('confirms before deleting what is selected', async () => {
    const wrapper = mount(RecordingsSelectionBar, { props: { items: picked, total: 5 }, global: { stubs } })
    expect(wrapper.text()).toContain('2 selected')

    await wrapper.findAll('.u-button').find(button => button.text() === 'Delete (2)')!.trigger('click')
    expect(wrapper.get('.confirm .title').text()).toBe('Delete 1 full game and 1 clip?')
    expect(wrapper.emitted('delete')).toBeUndefined()

    await wrapper.get('.confirm-button').trigger('click')
    expect(wrapper.emitted('delete')).toHaveLength(1)
  })

  it('offers select all until everything shown is picked, and Delete only with a selection', () => {
    const all = mount(RecordingsSelectionBar, { props: { items: picked, total: 2 }, global: { stubs } })
    expect(all.findAll('.u-button').map(button => button.text())).not.toContain('Select all')

    const none = mount(RecordingsSelectionBar, { props: { items: [], total: 2 }, global: { stubs } })
    const labels = none.findAll('.u-button').map(button => button.text())
    expect(labels).toContain('Select all')
    expect(labels).not.toContain('Clear')
    expect(none.findAll('.u-button').find(button => button.text() === 'Delete')!.attributes('disabled')).toBeDefined()
  })

  it('favourites or unfavourites the selection', async () => {
    const wrapper = mount(RecordingsSelectionBar, { props: { items: [item('clip', 'a')], total: 2 }, global: { stubs } })
    await wrapper.findAll('.u-button').find(button => button.text() === 'Favourite')!.trigger('click')
    expect(wrapper.emitted('pin')).toHaveLength(1)

    await wrapper.setProps({ items: [item('clip', 'a', { pinned: true })] })
    expect(wrapper.findAll('.u-button').map(button => button.text())).toContain('Unfavourite')
  })

  it('leaves the mode on Escape', () => {
    const wrapper = mount(RecordingsSelectionBar, { props: { items: picked, total: 2 }, global: { stubs } })
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }))
    expect(wrapper.emitted('done')).toHaveLength(1)
    wrapper.unmount()
  })
})

describe('runEach', () => {
  it('carries on past a failure and returns the failed items with the first reason', async () => {
    const removed: string[] = []
    const { failed, reason } = await runEach(['a', 'b', 'c', 'd'], async (id) => {
      if (id === 'b' || id === 'd') throw new Error(`${id} is still being recorded`)
      removed.push(id)
    })
    expect(removed).toEqual(['a', 'c'])
    expect(failed).toEqual(['b', 'd'])
    expect(reason).toBe('Error: b is still being recorded')
  })

  it('reports nothing when everything goes', async () => {
    expect(await runEach(['a'], async () => {})).toEqual({ failed: [], reason: '' })
  })
})

describe('useRecordingSelection', () => {
  const cards = [item('game', 'g'), item('clip', 'a'), item('clip', 'b'), item('clip', 'c')]
  const keys = (items: LibraryItem[]) => items.map(selectionKey)

  it('toggles cards, takes Shift ranges from the last one toggled, and selects all or none', () => {
    const order = ref(cards)
    const selection = useRecordingSelection(order, async () => [], async () => [])
    selection.selecting.value = true

    selection.toggle(cards[1]!, false)
    expect(keys(selection.picked.value)).toEqual(['clip-a'])
    expect(selection.isSelected(cards[1]!)).toBe(true)
    selection.toggle(cards[3]!, true)
    expect(keys(selection.picked.value)).toEqual(['clip-a', 'clip-b', 'clip-c'])
    selection.toggle(cards[2]!, false)
    expect(keys(selection.picked.value)).toEqual(['clip-a', 'clip-c'])

    selection.selectAll()
    expect(selection.picked.value).toHaveLength(4)
    selection.clear()
    expect(selection.picked.value).toHaveLength(0)
  })

  it('counts only the cards still shown', () => {
    const order = ref(cards)
    const selection = useRecordingSelection(order, async () => [], async () => [])
    selection.selecting.value = true
    selection.selectAll()
    order.value = cards.filter(card => card.kind === 'clip')
    expect(keys(selection.picked.value)).toEqual(['clip-a', 'clip-b', 'clip-c'])
  })

  it('is selected only in selection mode', () => {
    const selection = useRecordingSelection(ref(cards), async () => [], async () => [])
    selection.selectAll()
    expect(selection.isSelected(cards[0]!)).toBe(false)
  })

  it('closes the mode once everything is deleted', async () => {
    const deleteItems = vi.fn(async () => [])
    const selection = useRecordingSelection(ref(cards), deleteItems, async () => [])
    selection.selecting.value = true
    selection.toggle(cards[0]!, false)
    await selection.deletePicked()
    expect(deleteItems).toHaveBeenCalledWith([cards[0]])
    expect(selection.selecting.value).toBe(false)
    expect(selection.picked.value).toHaveLength(0)
  })

  it('pins only the cards not pinned yet, then unpins once all are, staying in the mode', async () => {
    const pinItems = vi.fn(async () => [])
    const order = ref([item('clip', 'a', { pinned: true }), item('game', 'g'), item('clip', 'b')])
    const selection = useRecordingSelection(order, async () => [], pinItems)
    selection.selecting.value = true
    selection.selectAll()

    await selection.pinPicked()
    expect(pinItems).toHaveBeenLastCalledWith([order.value[1], order.value[2]], true)
    expect(selection.selecting.value).toBe(true)

    order.value = order.value.map(card => ({ ...card, pinned: true }))
    await selection.pinPicked()
    expect(pinItems).toHaveBeenLastCalledWith(order.value, false)
  })

  it('writes nothing without a selection', async () => {
    const pinItems = vi.fn(async () => [])
    await useRecordingSelection(ref(cards), async () => [], pinItems).pinPicked()
    expect(pinItems).not.toHaveBeenCalled()
  })

  it('keeps what could not be deleted selected', async () => {
    const selection = useRecordingSelection(ref(cards), async items => items.filter(card => card.kind === 'game'), async () => [])
    selection.selecting.value = true
    selection.selectAll()
    await selection.deletePicked()
    expect(selection.selecting.value).toBe(true)
    expect(keys(selection.picked.value)).toEqual(['game-g'])
  })
})
