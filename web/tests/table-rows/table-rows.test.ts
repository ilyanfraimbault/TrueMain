import { afterEach, describe, expect, it, vi } from 'vitest'
import { clickedRowLink, openClickedRow, wantsNewTab } from '#common/utils/table-rows'

// The DOM `UTable` renders: header and body rows both carry `data-slot="tr"`;
// each body row holds its destination link (`data-row-link`) and its own controls.
function table() {
  const root = document.createElement('table')
  const head = document.createElement('thead')
  const headRow = document.createElement('tr')
  headRow.setAttribute('data-slot', 'tr')
  const th = document.createElement('th')
  headRow.append(th)
  head.append(headRow)
  const body = document.createElement('tbody')
  const rows = ['/champions/ahri', '/champions/zed'].map((href) => {
    const row = document.createElement('tr')
    row.setAttribute('data-slot', 'tr')
    const cell = document.createElement('td')
    const text = document.createElement('span')
    const other = document.createElement('a')
    other.href = '/players/someone'
    const icon = document.createElement('img')
    other.append(icon)
    const name = document.createElement('a')
    name.setAttribute('href', href)
    name.setAttribute('data-row-link', '')
    const button = document.createElement('button')
    cell.append(text, other, name, button)
    row.append(cell)
    body.append(row)
    return { cell, text, icon, button }
  })
  root.append(head, body)
  document.body.append(root)
  return { th, rows }
}

const click = (target: Element) => {
  const event = new MouseEvent('click', { bubbles: true })
  target.dispatchEvent(event)
  return event
}

describe('clickedRowLink', () => {
  afterEach(() => {
    document.body.innerHTML = ''
  })

  it('follows the clicked row\'s own link from anywhere on the row', () => {
    const { rows } = table()
    expect(clickedRowLink(click(rows[1]!.text))).toBe('/champions/zed')
    expect(clickedRowLink(click(rows[0]!.cell))).toBe('/champions/ahri')
  })

  it('leaves clicks on the row\'s links and buttons to them', () => {
    const { rows } = table()
    expect(clickedRowLink(click(rows[0]!.icon))).toBeNull()
    expect(clickedRowLink(click(rows[0]!.button))).toBeNull()
  })

  it('ignores the header', () => {
    const { th } = table()
    expect(clickedRowLink(click(th))).toBeNull()
  })
})

describe('openClickedRow', () => {
  afterEach(() => {
    document.body.innerHTML = ''
    vi.unstubAllGlobals()
  })

  const fire = (target: Element, type: 'click' | 'auxclick', init: MouseEventInit = {}) => {
    const event = new MouseEvent(type, { bubbles: true, ...init })
    target.dispatchEvent(event)
    openClickedRow(event)
  }

  it('navigates in place, or to a new tab on Ctrl and middle click', () => {
    const navigate = vi.fn()
    vi.stubGlobal('navigateTo', navigate)
    const { rows } = table()

    fire(rows[0]!.text, 'click')
    fire(rows[1]!.text, 'click', { ctrlKey: true })
    fire(rows[1]!.text, 'auxclick', { button: 1 })

    expect(navigate.mock.calls).toEqual([
      ['/champions/ahri', undefined],
      ['/champions/zed', { open: { target: '_blank' } }],
      ['/champions/zed', { open: { target: '_blank' } }],
    ])
  })

  it('ignores a right-button auxclick and clicks that resolve no row', () => {
    const navigate = vi.fn()
    vi.stubGlobal('navigateTo', navigate)
    const { th, rows } = table()

    fire(rows[0]!.text, 'auxclick', { button: 2 })
    fire(th, 'click')

    expect(navigate).not.toHaveBeenCalled()
  })
})

describe('wantsNewTab', () => {
  it('reads Ctrl, Cmd and the middle button as a new tab', () => {
    expect(wantsNewTab(new MouseEvent('click', { ctrlKey: true }))).toBe(true)
    expect(wantsNewTab(new MouseEvent('click', { metaKey: true }))).toBe(true)
    expect(wantsNewTab(new MouseEvent('auxclick', { button: 1 }))).toBe(true)
    expect(wantsNewTab(new MouseEvent('click'))).toBe(false)
    expect(wantsNewTab(new KeyboardEvent('keydown', { key: 'Enter' }))).toBe(false)
  })
})
