import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it, vi } from 'vitest'
import { BuilderChampionSearch, UApp } from '#components'
import type { ChampionStaticListItem } from '#shared/types/static-data'

/**
 * The matchup board's champion search keeps what is typed as soon as it opens,
 * before its lazy input exists: typing "Yasuo" right after opening a slot, then
 * Enter, picks Yasuo rather than the first unfiltered row.
 *
 * One test per file on purpose: only the first open of the file loads the
 * palette chunk, and only that open has the window where the input is missing.
 */
const champions: ChampionStaticListItem[] = [
  { championId: 266, name: 'Aatrox', iconUrl: '' },
  { championId: 157, name: 'Yasuo', iconUrl: '' },
  { championId: 238, name: 'Zed', iconUrl: '' },
]

const paletteInput = () => document.querySelector<HTMLInputElement>('[role="dialog"] input')

describe('matchup champion search type-ahead', () => {
  it('keeps a name and an Enter typed before the input exists, and picks that champion', async () => {
    const selected = vi.fn()
    const open = ref(false)
    await mountSuspended(defineComponent({
      setup: () => () => h(UApp, null, () => h(BuilderChampionSearch, {
        'champions': champions,
        'championId': null,
        'title': 'Opponent',
        'open': open.value,
        'onUpdate:open': (value: boolean) => { open.value = value },
        'onSelect': selected,
      })),
    }), { attachTo: document.body })

    // The board's click: the keys come in later tasks, once the prop has flushed.
    open.value = true
    await nextTick()
    expect(paletteInput()).toBeNull()
    for (const key of ['Y', 'a', 's', 'x', 'Backspace', 'u', 'o', 'Enter']) {
      const target = document.activeElement ?? document.body
      target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }))
    }

    const input = await vi.waitFor(() => {
      expect(paletteInput()).not.toBeNull()
      return paletteInput()!
    }, { timeout: 15_000 })
    await vi.waitFor(() => expect(input.value).toBe('Yasuo'))
    // The early Enter is held until the list has followed the term.
    await vi.waitFor(() => expect(selected).toHaveBeenCalled())
    expect(selected).toHaveBeenCalledExactlyOnceWith(157)
  })
})
