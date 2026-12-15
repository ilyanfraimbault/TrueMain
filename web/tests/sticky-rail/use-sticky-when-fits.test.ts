import { afterEach, describe, expect, it, vi } from 'vitest'
import * as vue from 'vue'

/**
 * The champion page's right rail sticks under the header only while it fits
 * in the viewport (#2813): a taller rail would pin its top and hide its end.
 * The browser's geometry is stubbed; what is tested is the rule and the
 * re-measuring (on the rail's resizes and the window's), plus the clean-up.
 *
 * Same auto-import stand-in as `tests/visible-once`: the composable is app
 * code written against Nuxt's auto-imports.
 */
Object.assign(globalThis, {
  ref: vue.ref,
  watch: vue.watch,
  onBeforeUnmount: vue.onBeforeUnmount,
})

const { stickyFits, useStickyWhenFits } = await import('~/composables/useStickyWhenFits')

class FakeResizeObserver {
  static instances: FakeResizeObserver[] = []
  observed: unknown[] = []
  disconnected = false

  constructor(readonly callback: () => void) {
    FakeResizeObserver.instances.push(this)
  }

  observe(target: unknown) {
    this.observed.push(target)
  }

  disconnect() {
    this.disconnected = true
  }
}

function rail(height: number, top: string) {
  const element = document.createElement('aside')
  element.style.top = top
  element.getBoundingClientRect = () => ({ height } as DOMRect)
  document.body.append(element)
  return element
}

function mountWith(element: HTMLElement | null) {
  let fits!: vue.Ref<boolean>
  const target = vue.shallowRef<HTMLElement | null>(element)
  const app = vue.createApp({
    setup() {
      fits = useStickyWhenFits(target)
      return () => null
    },
  })
  app.mount(document.createElement('div'))
  return { fits: () => fits.value, app, target }
}

describe('stickyFits', () => {
  it('sticks a column that fits below its offset, the edge included', () => {
    expect(stickyFits(600, 900, 88)).toBe(true)
    expect(stickyFits(812, 900, 88)).toBe(true)
  })

  it('lets a taller column scroll with the page', () => {
    expect(stickyFits(813, 900, 88)).toBe(false)
  })

  it('never sticks before a measure or without a resolved offset', () => {
    expect(stickyFits(0, 900, 88)).toBe(false)
    expect(stickyFits(400, 900, Number.NaN)).toBe(false)
  })
})

describe('useStickyWhenFits', () => {
  afterEach(() => {
    FakeResizeObserver.instances = []
    vi.unstubAllGlobals()
    document.body.replaceChildren()
  })

  it('measures on mount, then again on the rail\'s and the window\'s resizes', () => {
    vi.stubGlobal('ResizeObserver', FakeResizeObserver)
    vi.stubGlobal('innerHeight', 900)
    let height = 500
    const element = rail(0, '88px')
    element.getBoundingClientRect = () => ({ height } as DOMRect)

    const { fits, app } = mountWith(element)
    expect(fits()).toBe(true)
    const observer = FakeResizeObserver.instances[0]!
    expect(observer.observed).toEqual([element])

    height = 1200
    observer.callback()
    expect(fits()).toBe(false)

    height = 500
    vi.stubGlobal('innerHeight', 560)
    window.dispatchEvent(new Event('resize'))
    expect(fits()).toBe(false)

    vi.stubGlobal('innerHeight', 900)
    window.dispatchEvent(new Event('resize'))
    expect(fits()).toBe(true)

    app.unmount()
    expect(observer.disconnected).toBe(true)
  })

  it('stays put without a rail, and measures once where ResizeObserver is missing', () => {
    vi.stubGlobal('ResizeObserver', undefined)
    expect(mountWith(null).fits()).toBe(false)

    vi.stubGlobal('innerHeight', 900)
    const { fits, app } = mountWith(rail(400, '88px'))
    expect(fits()).toBe(true)
    app.unmount()
  })

  it('follows the element as it is set and removed, before any mounted hook', () => {
    vi.stubGlobal('ResizeObserver', FakeResizeObserver)
    vi.stubGlobal('innerHeight', 900)
    const { fits, target, app } = mountWith(null)
    expect(fits()).toBe(false)

    const element = rail(400, '88px')
    target.value = element
    expect(fits()).toBe(true)
    const observer = FakeResizeObserver.instances[0]!
    expect(observer.observed).toEqual([element])

    target.value = null
    expect(fits()).toBe(false)
    expect(observer.disconnected).toBe(true)
    app.unmount()
  })

  it('never sticks where the offset does not apply (the stacked layout)', () => {
    vi.stubGlobal('ResizeObserver', FakeResizeObserver)
    vi.stubGlobal('innerHeight', 900)
    expect(mountWith(rail(400, 'auto')).fits()).toBe(false)
  })
})
