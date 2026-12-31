import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { onBeforeUnmount, onMounted, toValue } from 'vue'
import RecapPlayer from '../app/components/recap/RecapPlayer.vue'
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

const global = { stubs: { ...uiStubs, RecapPlayerControls: true, RecapTimeline: { name: 'RecapTimeline', props: ['editable', 'moments'], emits: ['seek'], template: '<div class="timeline" @click="$emit(\'seek\', 40_000)" />' } } }
const props = { src: '/a.mp4', lengthMs: 100_000, moments: [] }
const press = (key: string, target: Element = document.body) => {
  const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true })
  target.dispatchEvent(event)
  return event.defaultPrevented
}

describe('RecapPlayer', () => {
  it('shows a picture and a timeline that only seeks on the page, one that cuts in the editor', async () => {
    const row = mount(RecapPlayer, { props: { ...props, poster: '/a.jpg' }, slots: { label: 'Full game' }, global, attachTo: document.body })
    expect(row.get('video').attributes('poster')).toBe('/a.jpg')
    expect(row.getComponent({ name: 'RecapTimeline' }).props('editable')).toBe(false)
    await row.get('.timeline').trigger('click')
    expect((row.get('video').element as HTMLVideoElement).currentTime).toBe(40)
    expect(row.text()).toContain('Full game')
    press(' ')
    await row.vm.$nextTick()
    expect(play).toHaveBeenCalledOnce()
    expect(row.text()).not.toContain('Full game')

    const editor = mount(RecapPlayer, { props: { ...props, editable: true }, global })
    expect(editor.getComponent({ name: 'RecapTimeline' }).props('editable')).toBe(true)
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
