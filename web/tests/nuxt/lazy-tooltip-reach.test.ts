import { mountSuspended } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import { afterEach, describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { GameTooltipItemIcon, UApp } from '#components'
import type { StaticItemData } from '#shared/types/static-data'

// An item card must open for a keyboard and a touch reader too, not only on a mouse
// hover (#2726) — while still mounting nothing until someone reaches for it (#1585).

const item = {
  id: 3078,
  name: 'Trinity Force',
  iconUrl: 'https://ddragon.leagueoflegends.com/cdn/16.20.1/img/item/3078.png',
  description: '',
  totalGold: 3333,
} as unknown as StaticItemData

const Icon = (focusable: boolean) => defineComponent({
  setup: () => () => h(UApp, null, () => h(GameTooltipItemIcon, { item, focusable })),
})

const card = () => document.body.querySelector('[data-slot="content"]')
const wait = (ms: number) => new Promise(resolve => setTimeout(resolve, ms))

describe('LazyTooltip reach', () => {
  afterEach(() => {
    document.body.innerHTML = ''
  })

  it('mounts no card machinery before the icon is reached', async () => {
    const wrapper = await mountSuspended(Icon(true))

    expect(wrapper.find('[data-grace-area-trigger]').exists()).toBe(false)
    expect(card()).toBeNull()
  })

  it('makes the icon a named keyboard stop only where the call site asks', async () => {
    const focusable = await mountSuspended(Icon(true))
    const plain = await mountSuspended(Icon(false))

    const stop = focusable.find('[tabindex="0"]')
    expect(stop.attributes('role')).toBe('button')
    expect(stop.attributes('aria-label')).toBe('Trinity Force')
    expect(plain.find('[tabindex]').exists()).toBe(false)
  })

  it('opens the card on keyboard focus and keeps the focus on the icon', async () => {
    const wrapper = await mountSuspended(Icon(true), { attachTo: document.body })
    const before = wrapper.find<HTMLElement>('[tabindex="0"]').element

    before.focus()
    await flushPromises()
    await wait(200)

    const after = wrapper.find<HTMLElement>('[tabindex="0"]').element
    expect(after).not.toBe(before)
    expect(document.activeElement).toBe(after)
    expect(card()?.textContent).toContain('Trinity Force')
    wrapper.unmount()
  })

  it('opens the card on a tap, and ignores the mouse events a tap emulates', async () => {
    const wrapper = await mountSuspended(Icon(true), { attachTo: document.body })
    const icon = wrapper.find('[tabindex="0"]')

    await icon.trigger('pointerdown', { pointerType: 'touch' })
    await icon.trigger('pointerup', { pointerType: 'touch' })
    await icon.trigger('mouseover')
    await flushPromises()

    expect(card()?.textContent).toContain('Trinity Force')
    wrapper.unmount()
  })
})
