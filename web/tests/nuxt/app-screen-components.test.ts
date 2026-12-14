import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { OverlayObjectivesStrip, OverlayWinProbabilityBar, RecapHeaderBar, RecapSidePanel } from '#components'

// The app's screens `/download` renders (`web/layers/common`), in the states
// the page's sample never reaches: the app's own, a game later on.

describe('RecapHeaderBar', () => {
  it('names a kept game and hands every call back to its host', async () => {
    const wrapper = await mountSuspended(RecapHeaderBar, {
      props: { title: 'Ahri · Defeat', kept: true, revealLabel: 'Show in Explorer', backTo: '/recordings' },
      slots: { default: () => 'Ranked Flex' },
    })

    expect(wrapper.text()).toContain('Ahri · Defeat')
    expect(wrapper.text()).toContain('Ranked Flex')
    expect(wrapper.text()).toContain('Kept · exempt from budget')
    expect(wrapper.find('a[href="/recordings"]').exists()).toBe(true)

    const buttons = wrapper.findAll('button')
    for (const button of buttons) await button.trigger('click')
    expect(Object.keys(wrapper.emitted())).toEqual(expect.arrayContaining(['keep', 'reveal', 'delete']))
  })
})

describe('RecapSidePanel', () => {
  const row = (id: string, to: string | null, adjustable: boolean) => ({
    id,
    title: `Clip ${id}`,
    favorite: false,
    durationMs: 20_000,
    origin: { icon: 'i-lucide-scissors', label: 'Cut' },
    to,
    adjustable,
  })

  it('links a saved clip to its page and offers to move the range of one on this computer', async () => {
    const wrapper = await mountSuspended(RecapSidePanel, {
      props: { drafts: [], selected: null, saved: [row('a', '/recordings/clips/a', true), row('b', null, false)], moments: [], currentMs: 0 },
    })

    expect(wrapper.find('a[href="/recordings/clips/a"]').text()).toContain('Clip a')
    expect(wrapper.findAll('a')).toHaveLength(1)

    await wrapper.find('button[aria-label="Adjust the range of Clip a"]').trigger('click')
    expect(wrapper.emitted('adjust')).toEqual([['a']])
    expect(wrapper.find('button[aria-label="Adjust the range of Clip b"]').exists()).toBe(false)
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
