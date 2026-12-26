import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { AppMark } from '#components'

// The mark paints its stroke with its own gradient, or with the text colour
// where a control's mark has to follow the control's state.
describe('AppMark', () => {
  it('strokes the mark with a gradient of its own', async () => {
    const wrapper = await mountSuspended(AppMark)

    const id = wrapper.get('linearGradient').attributes('id')
    expect(id).toMatch(/^tm-mark-/)
    expect(wrapper.get('path').attributes('stroke')).toBe(`url(#${id})`)
  })

  it('strokes in currentColor with no gradient when monochrome', async () => {
    const wrapper = await mountSuspended(AppMark, { props: { monochrome: true } })

    expect(wrapper.find('linearGradient').exists()).toBe(false)
    expect(wrapper.get('path').attributes('stroke')).toBe('currentColor')
  })
})
