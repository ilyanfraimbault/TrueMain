import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { OverlayObjectivesStrip, OverlayWinProbabilityBar, RecapHeaderBar, RecapSidePanel } from '#components'

// The app's screens `/download` renders (`web/layers/common`), in the states
// the page's sample never reaches: the app's own, a game later on.

describe('RecapHeaderBar', () => {
  it('names the game and hands every call back to its host', async () => {
    const wrapper = await mountSuspended(RecapHeaderBar, {
      props: { title: 'Ahri · Defeat', revealLabel: 'Show in Explorer' },
      slots: { default: () => 'Ranked Flex' },
    })

    expect(wrapper.text()).toContain('Ahri · Defeat')
    expect(wrapper.text()).toContain('Ranked Flex')

    const buttons = wrapper.findAll('button')
    for (const button of buttons) await button.trigger('click')
    expect(Object.keys(wrapper.emitted())).toEqual(expect.arrayContaining(['reveal', 'delete', 'close']))
  })
})

describe('RecapSidePanel', () => {
  const row = (id: string, adjustable: boolean) => ({
    id,
    title: `Clip ${id}`,
    favorite: false,
    durationMs: 20_000,
    origin: { icon: 'i-lucide-scissors', label: 'Cut' },
    adjustable,
  })

  it('plays a saved clip and offers to move the range of one on this computer', async () => {
    const wrapper = await mountSuspended(RecapSidePanel, {
      props: { drafts: [], selected: null, saved: [row('a', true), row('b', false)], moments: [], currentMs: 0 },
    })

    await wrapper.find('button[title="Play Clip b"]').trigger('click')
    expect(wrapper.emitted('play')).toEqual([['b']])

    await wrapper.find('button[aria-label="Adjust the range of Clip a"]').trigger('click')
    expect(wrapper.emitted('adjust')).toEqual([['a']])
    expect(wrapper.find('button[aria-label="Adjust the range of Clip b"]').exists()).toBe(false)
  })

  it('proposes plays above the moments: a look at one, then a click adds it', async () => {
    const clip = (key: string, over: object = {}) => ({ key, title: `Play ${key}`, startMs: 60_000, endMs: 80_000, momentMs: 70_000, added: false, saving: false, ...over })
    const props = { drafts: [], selected: null, saved: [], moments: [], currentMs: 0 }
    const wrapper = await mountSuspended(RecapSidePanel, {
      props: { ...props, ready: [clip('a'), clip('b', { added: true })], readyEmpty: 'They come with the result.' },
      slots: { still: ({ clip }: { clip: { key: string } }) => `still ${clip.key}` },
    })
    await wrapper.findAll('[role="tab"]').find(tab => tab.text().includes('Moments'))!.trigger('mousedown', { button: 0 })

    expect(wrapper.text()).toContain('Ready to add · 1')
    expect(wrapper.text()).toContain('still a')
    expect(wrapper.text()).toContain('The whole game')
    await wrapper.find('button[title="Play Play a"]').trigger('click')
    await wrapper.find('button[aria-label="Add Play a to your clips"]').trigger('click')
    expect(wrapper.emitted('playReady')).toEqual([['a']])
    expect(wrapper.emitted('addReady')).toEqual([['a']])
    expect(wrapper.find('button[aria-label="Add Play b to your clips"]').exists()).toBe(false)

    await wrapper.setProps({ ready: [] })
    expect(wrapper.text()).toContain('They come with the result.')
    await wrapper.setProps({ ready: undefined })
    expect(wrapper.text()).not.toContain('Ready to add')
  })
})

describe('OverlayObjectivesStrip', () => {
  it('lights a camp that stands, and keeps the pit\'s spot before the first drake', async () => {
    const wrapper = await mountSuspended(OverlayObjectivesStrip, {
      props: {
        pills: [{ key: 'baron', name: 'Baron Nashor', icon: '/baron.png', state: 'up', countdown: null, soon: false }],
        blue: [],
        red: [],
        next: null,
      },
    })

    expect(wrapper.find('[data-objective="baron"] [data-up]').exists()).toBe(true)
    expect(wrapper.find('[data-countdown]').exists()).toBe(false)
    expect(wrapper.find('[data-next]').exists()).toBe(false)
  })
})

describe('OverlayWinProbabilityBar', () => {
  it('splits the bar between both sides', async () => {
    const wrapper = await mountSuspended(OverlayWinProbabilityBar, { props: { ours: 38 } })

    expect(wrapper.text()).toContain('38%')
    expect(wrapper.text()).toContain('62%')
  })
})
