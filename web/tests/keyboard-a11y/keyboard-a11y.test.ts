import { describe, expect, it } from 'vitest'
import { championListStatus, groupedEntryCount } from '#common/utils/champion-list-status'
import { rovingIndex } from '#common/utils/roving-index'
import { ANY_POSITION, positionFromRadio, rolePickerRadioItems } from '#common/utils/role-picker'
import { POSITION_OPTIONS } from '#shared/utils/positions'

// The keyboard and screen-reader helpers of #2752.
describe('championListStatus', () => {
  it('says nothing until the count is known', () => {
    expect(championListStatus({ total: null })).toBe('')
  })

  it('names an empty result', () => {
    expect(championListStatus({ total: 0, page: 1, pageSize: 50 })).toBe('No champions match these filters')
  })

  it('counts the rows, singular and grouped', () => {
    expect(championListStatus({ total: 1 })).toBe('1 champion')
    expect(championListStatus({ total: 1204 })).toBe('1,204 champions')
  })

  it('adds the page only when there is more than one', () => {
    expect(championListStatus({ total: 40, page: 1, pageSize: 50 })).toBe('40 champions')
    expect(championListStatus({ total: 142, page: 2, pageSize: 50 })).toBe('142 champions · page 2 of 3')
  })
})

describe('groupedEntryCount', () => {
  it('counts the rows across every group', () => {
    expect(groupedEntryCount([{ entries: [1, 2] }, { entries: [] }, { entries: [3] }])).toBe(3)
    expect(groupedEntryCount([])).toBe(0)
  })
})

describe('rovingIndex', () => {
  it('steps with the arrows and stops at the ends', () => {
    expect(rovingIndex(0, 'ArrowRight', 3)).toBe(1)
    expect(rovingIndex(1, 'ArrowDown', 3)).toBe(2)
    expect(rovingIndex(2, 'ArrowRight', 3)).toBe(2)
    expect(rovingIndex(2, 'ArrowLeft', 3)).toBe(1)
    expect(rovingIndex(0, 'ArrowUp', 3)).toBe(0)
  })

  it('jumps to the ends with Home and End', () => {
    expect(rovingIndex(1, 'Home', 5)).toBe(0)
    expect(rovingIndex(1, 'End', 5)).toBe(4)
  })

  it('leaves every other key, and an empty band, alone', () => {
    expect(rovingIndex(0, 'Tab', 3)).toBeNull()
    expect(rovingIndex(0, 'Enter', 3)).toBeNull()
    expect(rovingIndex(0, 'ArrowRight', 0)).toBeNull()
  })

  it('leaves a key held with a modifier to the browser', () => {
    expect(rovingIndex(1, 'ArrowLeft', 3, true)).toBeNull()
    expect(rovingIndex(1, 'End', 3, true)).toBeNull()
  })

  it('clamps a stop left past the end of a shrunk band', () => {
    expect(rovingIndex(9, 'ArrowLeft', 3)).toBe(1)
  })
})

describe('role picker radios', () => {
  it('leads with "All positions" when it has an icon, then the positions in order', () => {
    const items = rolePickerRadioItems(POSITION_OPTIONS, 'fill.png')
    expect(items.map(item => item.value)).toEqual([ANY_POSITION, 'TOP', 'JUNGLE', 'MIDDLE', 'BOTTOM', 'UTILITY'])
    expect(items[0]).toEqual({ value: ANY_POSITION, label: 'All positions', iconUrl: 'fill.png' })
  })

  it('drops "All positions" without an icon', () => {
    expect(rolePickerRadioItems(POSITION_OPTIONS.slice(0, 2), null).map(item => item.label)).toEqual(['Top', 'Jungle'])
  })

  it('reads a checked radio back as a position, "All" as null', () => {
    expect(positionFromRadio('MIDDLE')).toBe('MIDDLE')
    expect(positionFromRadio(ANY_POSITION)).toBeNull()
    expect(positionFromRadio(undefined)).toBeNull()
  })
})
