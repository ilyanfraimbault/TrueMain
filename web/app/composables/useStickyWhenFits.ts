import type { Ref } from 'vue'

/**
 * Whether a column fits in the viewport below its sticky offset: its height
 * plus its resolved `top` no taller than the window. A sticky column taller
 * than that would pin its top and hide its end until the page's end pushed it
 * up, so such a column scrolls with the page instead. False before the first
 * measure, and where `top` resolves to no length (the offset only applies on
 * the layouts that stick).
 */
export function stickyFits(height: number, viewportHeight: number, top: number): boolean {
  return height > 0 && Number.isFinite(top) && height + top <= viewportHeight
}

/**
 * Measures `target` against the window, again on each of its resizes (a panel
 * expanding, a section loading) and the window's. The caller gives the element
 * its `top` offset always and its `position: sticky` only while this is true.
 * Client-only: the server render never sticks.
 *
 * Follows the element itself (a sync watcher) rather than waiting for
 * `onMounted`: under the page's `<Suspense>`, a hydrated component's mounted
 * hooks and post-flush watchers wait until every lazy panel below the fold has
 * hydrated, which on the champion page means until the reader scrolls far down.
 */
export function useStickyWhenFits(target: Ref<HTMLElement | null | undefined>) {
  const fits = ref(false)
  let observer: ResizeObserver | null = null
  let listening = false

  function measure() {
    const element = target.value
    if (!element) {
      fits.value = false
      return
    }
    const top = Number.parseFloat(getComputedStyle(element).top)
    fits.value = stickyFits(element.getBoundingClientRect().height, window.innerHeight, top)
  }

  function release() {
    observer?.disconnect()
    observer = null
    if (listening) {
      window.removeEventListener('resize', measure)
      listening = false
    }
  }

  function follow(element: HTMLElement | null | undefined) {
    release()
    if (!element) {
      fits.value = false
      return
    }
    if (typeof ResizeObserver !== 'undefined') {
      observer = new ResizeObserver(measure)
      observer.observe(element)
    }
    window.addEventListener('resize', measure, { passive: true })
    listening = true
    measure()
  }

  const stop = watch(target, follow, { immediate: true, flush: 'sync' })

  onBeforeUnmount(() => {
    stop()
    release()
  })

  return fits
}
