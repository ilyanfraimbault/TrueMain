import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { HomeTierlistPanel, HomeTierlistPanelSkeleton } from '#components'

/**
 * The home page carries no eyebrow (#2552, #2721): a panel title is a
 * sentence-case heading, and the tier-list teaser says what it lists.
 */

describe('home tier-list teaser title', () => {
  it('is a sentence-case heading, not an uppercase label', async () => {
    const wrapper = await mountSuspended(HomeTierlistPanel, {
      props: { topRows: [], championsById: new Map() },
    })

    const title = wrapper.find('#home-tierlist-title')
    expect(title.text()).toBe('Top of the tier list')
    expect(title.classes()).toEqual(expect.arrayContaining(['text-sm', 'font-semibold']))
    expect(title.classes()).not.toContain('uppercase')
  })

  it('keeps the same title and link while loading', async () => {
    const wrapper = await mountSuspended(HomeTierlistPanelSkeleton)

    expect(wrapper.text()).toContain('Top of the tier list')
    expect(wrapper.find('a[href="/champions/tierlist"]').exists()).toBe(true)
  })
})
