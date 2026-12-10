import { describe, expect, it } from 'vitest'
import { keepOpenOnOwnTrigger } from '#common/utils/tap-card'

// A press on the open card's own trigger must not count as "outside" (#2726): the
// press dismissed the card and the tap's `pointerup` reopened it.

function pressOn(target: Element) {
  const event = new CustomEvent('dismissableLayer.pointerDownOutside', {
    cancelable: true,
    detail: { originalEvent: { target } as unknown as PointerEvent },
  })
  keepOpenOnOwnTrigger(event)
  return event.defaultPrevented
}

function trigger(state: 'open' | 'closed') {
  const element = document.createElement('span')
  element.setAttribute('data-grace-area-trigger', '')
  element.setAttribute('data-state', state)
  element.append(document.createElement('img'))
  return element
}

describe('keepOpenOnOwnTrigger', () => {
  it('keeps the card open when the press lands on its open trigger, or inside it', () => {
    const open = trigger('open')
    expect(pressOn(open)).toBe(true)
    expect(pressOn(open.querySelector('img')!)).toBe(true)
  })

  it('lets a press anywhere else close it, another icon included', () => {
    expect(pressOn(trigger('closed'))).toBe(false)
    expect(pressOn(document.createElement('div'))).toBe(false)
  })
})
