/**
 * The roving-tabindex step for a one-dimensional band of focusable marks
 * (#2752): the index an arrow, Home or End key moves to among `count` marks, or
 * `null` for any other key — the caller then leaves the event alone, so Tab
 * still leaves the band in one stop. Arrows stop at the ends rather than wrap:
 * the band is an axis, hardest to easiest, and wrapping would jump across it.
 * A key held with a modifier is never taken: Alt+Arrow is the browser's back and
 * forward, Ctrl / Cmd + Home / End the page's ends.
 */
export function rovingIndex(current: number, key: string, count: number, modified = false): number | null {
  if (count <= 0 || modified) return null
  const last = count - 1
  const from = Math.min(Math.max(current, 0), last)
  switch (key) {
    case 'ArrowRight':
    case 'ArrowDown':
      return Math.min(from + 1, last)
    case 'ArrowLeft':
    case 'ArrowUp':
      return Math.max(from - 1, 0)
    case 'Home':
      return 0
    case 'End':
      return last
    default:
      return null
  }
}
