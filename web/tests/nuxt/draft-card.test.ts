import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it } from 'vitest'
import { h } from 'vue'
import { DraftCard } from '#components'

/**
 * The draft card both apps draw a pick with: the site's matchup board and the
 * app's champion select. The control is the card, its focus a neutral outline
 * distinct from the selection ring.
 */

const ahri = { name: 'Ahri', art: 'https://ddragon.leagueoflegends.com/cdn/img/champion/loading/Ahri_0.jpg' }

describe('DraftCard', () => {
  it('draws a pick as its loading art, named by its title', async () => {
    const wrapper = await mountSuspended(DraftCard, { props: { champion: ahri, lane: 'MIDDLE' } })
    const button = wrapper.get('button')
    expect(button.attributes('type')).toBe('button')
    expect(button.attributes('title')).toBe('Ahri')
    expect(wrapper.get('img').attributes('src')).toBe(ahri.art)
    expect(button.classes()).toContain('focus-visible:outline-white/50')
    expect(button.classes()).toContain('focus-visible:outline-solid')
  })

  it('draws an empty slot as its lane glyph, with what the caller puts under it', async () => {
    const wrapper = await mountSuspended(DraftCard, {
      props: { champion: null, lane: 'JUNGLE' },
      slots: { empty: () => h('span', { class: 'suggested' }, 'Suggested') },
    })
    expect(wrapper.get('img').attributes('src')).toContain('jungle')
    expect(wrapper.find('.suggested').exists()).toBe(true)
    expect(wrapper.get('button').attributes('title')).toBeUndefined()
  })

  it('draws a known champion whose art is missing without the lane glyph', async () => {
    const wrapper = await mountSuspended(DraftCard, { props: { champion: { name: 'Ahri', art: null }, lane: 'MIDDLE' } })
    expect(wrapper.find('img').exists()).toBe(false)
  })

  it('rings the selected pick and its opponent apart, and a drop target in neutral', async () => {
    const ring = async (ring: 'selected' | 'opponent' | 'target' | null, variant: 'select' | 'board' = 'select') =>
      (await mountSuspended(DraftCard, { props: { champion: ahri, ring, variant } })).get('button').classes()

    expect(await ring('selected')).toEqual(expect.arrayContaining(['ring-2', 'ring-primary', 'shadow-[0_0_20px_-8px_var(--color-rosegold-400)]']))
    expect(await ring('opponent')).toContain('ring-primary/35')
    expect(await ring('target')).toContain('ring-accented')
    expect(await ring(null)).toContain('ring-white/5')

    expect(await ring('selected', 'board')).not.toContain('shadow-[0_0_20px_-8px_var(--color-rosegold-400)]')
    expect(await ring('opponent', 'board')).toContain('ring-primary/30')
    expect(await ring(null, 'board')).toEqual(expect.arrayContaining(['ring-default', 'hover:ring-accented', 'hover:bg-elevated']))
  })

  it('marks its side with a hairline and greys a pick still hovered', async () => {
    const wrapper = await mountSuspended(DraftCard, { props: { champion: ahri, team: 'enemy', tentative: true } })
    expect(wrapper.find('.bg-enemy\\/70').exists()).toBe(true)
    expect(wrapper.get('img').classes()).toEqual(expect.arrayContaining(['opacity-55', 'grayscale']))

    const board = await mountSuspended(DraftCard, { props: { champion: ahri, variant: 'board' } })
    expect(board.find('.bg-enemy\\/70').exists()).toBe(false)
    expect(board.get('img').classes()).not.toContain('grayscale')
  })

  it('takes the caller\'s overlay, attributes and click', async () => {
    const wrapper = await mountSuspended(DraftCard, {
      props: { champion: ahri },
      attrs: { 'aria-label': 'Build for Ahri', 'disabled': true, 'class': 'h-[140px]' },
      slots: { default: () => h('span', { class: 'tag' }, 'You') },
    })
    const button = wrapper.get('button')
    expect(button.attributes('aria-label')).toBe('Build for Ahri')
    expect(button.attributes('disabled')).toBeDefined()
    expect(button.classes()).toContain('h-[140px]')
    expect(wrapper.get('.tag').text()).toBe('You')
  })
})
