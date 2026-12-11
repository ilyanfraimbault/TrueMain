import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { RolePicker } from '#components'

// The position strip: one position (the filters), or several at once (the
// desktop kit's positions, #2205).
describe('RolePicker', () => {
  it('picks one position as a named radio group, "All positions" included', async () => {
    const wrapper = await mountSuspended(RolePicker, { props: { position: 'TOP' } })

    expect(wrapper.get('[role="radiogroup"]').attributes('aria-label')).toBe('Position')
    const radios = wrapper.findAll('[role="radio"]')
    expect(radios).toHaveLength(6)
    expect(radios[1]!.attributes('aria-checked')).toBe('true')
    expect(radios[0]!.attributes('aria-checked')).toBe('false')
    expect(wrapper.find('[aria-pressed]').exists()).toBe(false)

    await radios[3]!.trigger('click')
    await radios[0]!.trigger('click')
    expect(wrapper.emitted('update:position')).toEqual([['MIDDLE'], [null]])
  })

  it('checks "All positions" when no position is set, and drops it with hideAll', async () => {
    const all = await mountSuspended(RolePicker, { props: { position: null } })
    expect(all.findAll('[role="radio"]')[0]!.attributes('aria-checked')).toBe('true')

    const hidden = await mountSuspended(RolePicker, { props: { position: 'JUNGLE', hideAll: true, exclude: 'TOP', label: 'Partner position' } })
    expect(hidden.get('[role="radiogroup"]').attributes('aria-label')).toBe('Partner position')
    expect(hidden.findAll('[role="radio"]')).toHaveLength(4)
    expect(hidden.find('img[alt="All positions"]').exists()).toBe(false)
  })

  it('toggles several positions, kept in lane order, with no "All" button', async () => {
    const wrapper = await mountSuspended(RolePicker, { props: { positions: ['MIDDLE'] } })
    expect(wrapper.get('[role="group"]').attributes('aria-label')).toBe('Position')
    expect(wrapper.find('[aria-label="All positions"]').exists()).toBe(false)
    expect(wrapper.get('[aria-label="Middle"]').attributes('aria-pressed')).toBe('true')
    expect(wrapper.get('[aria-label="Top"]').attributes('aria-pressed')).toBe('false')
    await wrapper.get('[aria-label="Top"]').trigger('click')
    await wrapper.get('[aria-label="Middle"]').trigger('click')
    expect(wrapper.emitted('update:positions')).toEqual([[['TOP', 'MIDDLE']], [[]]])
  })
})
