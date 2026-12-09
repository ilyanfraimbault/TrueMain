import { flushPromises } from '@vue/test-utils'
import { mountSuspended } from '@nuxt/test-utils/runtime'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { BuilderChampionSearch, UApp } from '#components'
import type { ChampionStaticListItem } from '#shared/types/static-data'

/**
 * The matchup board's champion search must never make `Clear` the row Enter
 * picks while a name is typed (#2722): with a filled slot, typing "Yasuo" and
 * pressing Enter replaces the pick. On an empty term `Clear` stays reachable,
 * one ArrowUp away from the first champion.
 */
const champions = [
  { championId: 238, name: 'Zed', iconUrl: null },
  { championId: 157, name: 'Yasuo', iconUrl: null },
  { championId: 103, name: 'Ahri', iconUrl: null },
] as ChampionStaticListItem[]

afterEach(() => {
  document.body.innerHTML = ''
})

async function openSearch(championId: number | null) {
  const selected = vi.fn()
  // Mounted closed, then opened, as the board does.
  const open = ref(false)
  await mountSuspended(defineComponent({
    setup: () => () => h(UApp, null, () => h(BuilderChampionSearch, {
      champions,
      championId,
      title: 'Opponent',
      open: open.value,
      onSelect: selected,
    })),
  }), { attachTo: document.body })
  open.value = true
  await flushPromises()
  const input = await vi.waitFor(() => {
    const element = document.querySelector<HTMLInputElement>('input')
    expect(element).not.toBeNull()
    return element!
  }, { timeout: 15_000 })
  await vi.waitFor(() => expect(document.querySelector('[data-highlighted]')).not.toBeNull(), { timeout: 5_000 })
  return { input, selected }
}

function highlighted() {
  return document.querySelector('[data-highlighted]')?.textContent?.trim()
}

async function type(input: HTMLInputElement, value: string) {
  input.value = value
  input.dispatchEvent(new Event('input', { bubbles: true }))
  await flushPromises()
}

async function press(input: HTMLInputElement, key: string) {
  input.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true }))
  await flushPromises()
}

describe('matchup champion search', () => {
  it('picks the typed champion on Enter when the slot is filled', async () => {
    const { input, selected } = await openSearch(238)

    await type(input, 'Yasuo')
    await vi.waitFor(() => expect(highlighted()).toBe('Yasuo'))
    expect(document.body.textContent).not.toContain('Clear')

    await press(input, 'Enter')
    expect(selected).toHaveBeenCalledWith(157)
  })

  it('keeps Clear one ArrowUp away on an empty term', async () => {
    const { input, selected } = await openSearch(238)

    expect(highlighted()).toBe('Ahri')
    await press(input, 'ArrowUp')
    await vi.waitFor(() => expect(highlighted()).toBe('Clear'))

    await press(input, 'Enter')
    expect(selected).toHaveBeenCalledWith(null)
  })

  it('offers no Clear row on an empty slot', async () => {
    await openSearch(null)

    expect(highlighted()).toBe('Ahri')
    expect(document.body.textContent).not.toContain('Clear')
  })
})
