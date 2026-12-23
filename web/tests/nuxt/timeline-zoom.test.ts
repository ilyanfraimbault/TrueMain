import { mountSuspended } from '@nuxt/test-utils/runtime'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { useTimelineZoom } from '#common/composables/useTimelineZoom'

// A 1000 px track over a 100 s video: 1 px is 100 ms until zoomed.
const LENGTH = 100_000
const track = { getBoundingClientRect: () => ({ left: 0, right: 1000, width: 1000 }) } as unknown as HTMLElement

async function zoom(options: { currentMs?: number, dragging?: boolean } = {}) {
  const length = ref(LENGTH)
  const current = ref(options.currentMs ?? 50_000)
  let api!: ReturnType<typeof useTimelineZoom>
  await mountSuspended(defineComponent({
    setup() {
      api = useTimelineZoom({ lengthMs: () => length.value, currentMs: () => current.value, track: ref(track), dragging: () => options.dragging ?? false })
      return () => h('div')
    },
  }))
  return { api, length, current }
}

// The handler reads only these fields, so a plain object stands in for the DOM event.
const wheel = (init: { deltaX?: number, deltaY?: number, ctrlKey?: boolean, clientX?: number }) =>
  ({ deltaX: 0, deltaY: 0, ctrlKey: false, metaKey: false, altKey: false, clientX: 0, preventDefault: vi.fn(), ...init }) as unknown as WheelEvent

afterEach(() => vi.restoreAllMocks())

describe('the recap timeline zoom', () => {
  it('starts on the whole video and maps the track to it', async () => {
    const { api } = await zoom()
    expect(api.zoomed.value).toBe(false)
    expect(api.view.value).toEqual({ startMs: 0, spanMs: LENGTH })
    expect(api.msAt(250)).toBe(25_000)
    expect(api.msAt(-40)).toBe(0)
    expect(api.pct(25_000)).toBe('25%')
  })

  it('zooms in around the playhead, out again, and fits the video back', async () => {
    const { api } = await zoom({ currentMs: 80_000 })
    api.zoomStep(1)
    expect(api.zoomed.value).toBe(true)
    expect(api.view.value.spanMs).toBe(LENGTH / 2)
    expect(api.inView(80_000)).toBe(true)
    api.zoomStep(-1)
    expect(api.zoomed.value).toBe(false)
    api.zoomStep(1)
    api.setView({ startMs: 0, spanMs: LENGTH })
    expect(api.zoomed.value).toBe(false)
  })

  it('zooms with a pinch, and pans with a plain wheel only once zoomed', async () => {
    const { api } = await zoom()
    const plain = wheel({ deltaY: 30 })
    api.onWheel(plain)
    expect(plain.preventDefault).not.toHaveBeenCalled()
    expect(api.zoomed.value).toBe(false)

    const pinch = wheel({ deltaY: -50, ctrlKey: true, clientX: 500 })
    api.onWheel(pinch)
    expect(pinch.preventDefault).toHaveBeenCalled()
    expect(api.zoomed.value).toBe(true)

    const start = api.view.value.startMs
    const pan = wheel({ deltaX: 100, deltaY: 10 })
    api.onWheel(pan)
    expect(pan.preventDefault).toHaveBeenCalled()
    expect(api.view.value.startMs).toBeGreaterThan(start)
  })

  it('scrolls past an edge only while zoomed', async () => {
    const { api } = await zoom()
    api.scrollPastEdge(1100)
    expect(api.view.value.startMs).toBe(0)
    api.zoomStep(1)
    const start = api.view.value.startMs
    api.scrollPastEdge(1100)
    expect(api.view.value.startMs).toBeGreaterThan(start)
    api.scrollPastEdge(500)
    api.scrollPastEdge(-100)
    expect(api.view.value.startMs).toBeLessThan(start + 1)
  })

  it('pages to the playhead once a manual move has been held long enough', async () => {
    const now = vi.spyOn(performance, 'now').mockReturnValue(0)
    const { api, current } = await zoom({ currentMs: 10_000 })
    api.zoomStep(1)
    current.value = 90_000
    await nextTick()
    expect(api.inView(90_000)).toBe(false)

    now.mockReturnValue(10_000)
    current.value = 95_000
    await nextTick()
    expect(api.inView(95_000)).toBe(true)
  })

  it('fits a new video whole', async () => {
    const { api, length } = await zoom()
    api.zoomStep(1)
    length.value = 60_000
    await nextTick()
    expect(api.view.value).toEqual({ startMs: 0, spanMs: 60_000 })
  })
})
