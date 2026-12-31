/** Scroll an element into view: to its top, or — `nearest` — as little as it takes to show it. */
export function scrollToElement(element: HTMLElement | null, block: 'start' | 'nearest') {
  const still = window.matchMedia('(prefers-reduced-motion: reduce)').matches
  element?.scrollIntoView({ block, behavior: still ? 'auto' : 'smooth' })
}
