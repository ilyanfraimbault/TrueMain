import { renderTextToSvgTextElement } from '@unovis/ts'
import { describe, expect, it } from 'vitest'

// The chart wrappers (`components/charts/*`, here and in the admin) hand their
// tick formatters to @unovis/ts untouched (#2688). The axis writes each tick
// through `renderTextToSvgTextElement`, which since @unovis/ts 1.7 builds the
// tspans with `textContent`: a label is displayed exactly as written, and an
// escaped one is displayed with its entity — #842's `&lt;20m`, which the old XML
// string path used to decode, showed up on every champion page's Scaling axis.
//
// This pins that contract against the real library. If an upgrade goes back to
// parsing tick text as markup, these fail, and the labels need escaping again.

const SVG_NS = 'http://www.w3.org/2000/svg'

function renderTick(label: string): string {
  const text = document.createElementNS(SVG_NS, 'text')
  renderTextToSvgTextElement(text, { text: label, fontSize: 12 }, { width: 10_000 })
  return text.textContent ?? ''
}

describe('@unovis/ts axis tick text', () => {
  it.each(['<20m', '35m+', '20-25m', 'Nunu & Willump', '<20m & >35m'])('renders %s as written', (label) => {
    expect(renderTick(label)).toBe(label)
  })

  it('displays an escaped label with its entity, so the wrappers must not escape', () => {
    expect(renderTick('&lt;20m')).toBe('&lt;20m')
  })
})
