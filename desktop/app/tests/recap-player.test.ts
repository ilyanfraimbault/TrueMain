import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { onBeforeUnmount, onMounted, toValue } from 'vue'
import RecapPlayer from '../app/components/recap/RecapPlayer.vue'
import RecapSeekBar from '../app/components/recap/RecapSeekBar.vue'
import { useImmersivePlayer } from '../app/composables/useImmersivePlayer'
import { usePlaybackRate } from '../app/composables/usePlaybackRate'
import { usePlayerShortcuts } from '../app/composables/usePlayerShortcuts'
import { stubReactivity, stubUseState } from './nuxt-stubs'
import { uiStubs } from './nuxt-ui-stubs'

// The player outside Nuxt; `defineShortcuts` is reduced to what matters here:
// a key it knows is cancelled, then answered.
type Handlers = Record<string, (() => void) | undefined>
let listeners: ((event: KeyboardEvent) => void)[]

const play = vi.fn(async function (this: HTMLVideoElement) { this.dispatchEvent(new Event('play')) })
const pause = vi.fn()

beforeEach(() => {
  listeners = []
  play.mockClear()
  stubReactivity()
  stubUseState()
  HTMLMediaElement.prototype.play = play
  HTMLMediaElement.prototype.pause = pause
  Element.prototype.requestFullscreen = async () => {}
  for (const [name, value] of Object.entries({
    onMounted, onBeforeUnmount, useImmersivePlayer, usePlaybackRate, usePlayerShortcuts,
    insideTauri: () => false,
    useChampionStatics: () => ({ nameOf: () => 'Ahri', portraitOf: () => null }),
    defineShortcuts: (config: unknown) => {
      const listener = (event: KeyboardEvent) => {
        const run = (toValue(config as never) as Handlers)[event.key.toLowerCase()]
        if (!run) return
        event.preventDefault()
        run()
      }
      listeners.push(listener)
      window.addEventListener('keydown', listener)
    },
  })) vi.stubGlobal(name, value)
})
afterEach(() => {
  for (const listener of listeners) window.removeEventListener('keydown', listener)
  document.body.innerHTML = ''
  vi.unstubAllGlobals()
})

const global = { components: { RecapSeekBar }, stubs: { ...uiStubs, RecapPlayerControls: true, RecapTimeline: { name: 'RecapTimeline', template: '<div class="timeline" />' } } }
const props = { src: '/a.mp4', lengthMs: 100_000, moments: [] }
const press = (key: string, target: Element = document.body) => {
  const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true })
  target.dispatchEvent(event)
  return event.defaultPrevented
}

describe('RecapPlayer', () => {
  it('shows a picture and a seek bar on the page, the timeline in the editor', async () => {
    const row = mount(RecapPlayer, { props: { ...props, poster: '/a.jpg' }, slots: { label: 'Full game' }, global, attachTo: document.body })
    expect(row.get('video').attributes('poster')).toBe('/a.jpg')
    expect(row.find('[role="slider"]').exists()).toBe(true)
    expect(row.find('.timeline').exists()).toBe(false)
    expect(row.text()).toContain('Full game')
    press(' ')
    await row.vm.$nextTick()
    expect(play).toHaveBeenCalledOnce()
    expect(row.text()).not.toContain('Full game')

    const editor = mount(RecapPlayer, { props: { ...props, editable: true }, global })
    expect(editor.find('.timeline').exists()).toBe(true)
    expect(editor.find('[role="slider"]').exists()).toBe(false)
  })

  it('leaves its keys to a dialog open over it, and to the player inside', () => {
    mount(RecapPlayer, { props, global, attachTo: document.body })
    const dialog = document.createElement('div')
    dialog.setAttribute('role', 'dialog')
    document.body.append(dialog)
    expect(press('Escape')).toBe(false)
    expect(press(' ')).toBe(false)
    expect(play).not.toHaveBeenCalled()

    const editor = mount(RecapPlayer, { props: { ...props, editable: true }, global, attachTo: dialog })
    press('i')
    expect(editor.emitted('setIn')).toEqual([[0]])
    press(' ')
    expect(play).toHaveBeenCalledOnce()
    editor.unmount()
  })

  it('takes Esc only in full screen, and Space only off the page\'s other controls', async () => {
    mount(RecapPlayer, { props, global, attachTo: document.body })
    expect(press('Escape')).toBe(false)
    press('f')
    expect(press('Escape')).toBe(true)
    expect(press('Escape')).toBe(false)

    const control = document.createElement('button')
    document.body.append(control)
    expect(press(' ', control)).toBe(false)
    expect(press(' ')).toBe(true)
  })
})

describe('RecapSeekBar', () => {
  it('seeks where it is pressed and follows the drag', async () => {
    const wrapper = mount(RecapSeekBar, { props: { lengthMs: 100_000, currentMs: 25_000 } })
    const bar = wrapper.get('[role="slider"]')
    expect(bar.attributes('aria-valuenow')).toBe('25')
    bar.element.getBoundingClientRect = () => ({ left: 0, width: 200 }) as DOMRect
    bar.element.setPointerCapture = () => {}
    await bar.trigger('pointermove', { clientX: 10 })
    await bar.trigger('pointerdown', { button: 0, clientX: 100 })
    await bar.trigger('pointermove', { clientX: 400 })
    await bar.trigger('pointerup')
    await bar.trigger('pointermove', { clientX: 0 })
    expect(wrapper.emitted('seek')).toEqual([[50_000], [100_000]])
  })
})
