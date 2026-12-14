import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed } from 'vue'
import DraftSuggestionCard from '#common/components/draft/DraftSuggestionCard.vue'
import type { DraftReasonReadModel } from '#shared/contract/api'
import type { PlayerGame } from '~/types/record'
import { comfortOf, comfortShort, COMFORT_GAMES } from '~/utils/draft-comfort'
import { describeReason } from '~/utils/draft-reasons'
import { winRateTone } from '#common/utils/rate-tone'

/**
 * The player's comfort on a suggested pick: counted from their own
 * recent games, said on the card's hover beside the measured reasons, never
 * part of the order.
 */

const game = (championId: number, win: boolean, remake = false) => ({ championId, win, remake }) as PlayerGame

describe('comfortOf', () => {
  it('counts the champion over the latest games, wins apart', () => {
    const games = [game(1, true), game(2, false), game(1, false), game(1, true), game(3, true)]
    expect(comfortOf(games, 1)).toEqual({ played: 3, of: 5, wins: 2 })
  })

  it('leaves remakes out and stops at the first page of history', () => {
    const games = [game(1, false, true), ...Array.from({ length: COMFORT_GAMES }, () => game(2, true)), game(1, true)]
    expect(comfortOf(games, 1)).toBeNull()
    expect(comfortOf(games, 2)).toEqual({ played: COMFORT_GAMES, of: COMFORT_GAMES, wins: COMFORT_GAMES })
  })

  it('says the count in a few words', () => {
    expect(comfortShort({ played: 12, of: 20, wins: 7 })).toBe('12 of last 20')
  })
})

const global = {
  stubs: {
    ChampionArt: true,
    TierBadge: true,
    UIcon: true,
    UBadge: { template: '<span class="badge"><slot /></span>' },
  },
}

const teamFit: DraftReasonReadModel = {
  kind: 'teamFit',
  championId: null,
  position: null,
  delta: 0.021,
  games: 1240,
  rate: null,
  probability: null,
  share: null,
  count: null,
  of: null,
  tentative: false,
  axis: 'AllyMagicDamage',
  bucket: 'Low',
}

beforeEach(() => {
  vi.stubGlobal('computed', computed)
  vi.stubGlobal('useChampionStatics', () => ({ nameOf: () => 'Ahri' }))
  vi.stubGlobal('describeReason', describeReason)
  vi.stubGlobal('winRateTone', winRateTone)
})

afterEach(() => vi.unstubAllGlobals())

describe('DraftSuggestionCard', () => {
  const props = { champion: { name: 'Ahri', art: null }, thin: false, tier: null, focused: true, height: 1 }
  const lead = (reasons: DraftReasonReadModel[]) => (reasons[0] ? describeReason(reasons[0], () => 'Ahri', 'MIDDLE') : null)

  it('leads with its first reason, its comfort a chip, and no tooltip', () => {
    const wrapper = mount(DraftSuggestionCard, {
      props: { ...props, lead: lead([teamFit]), comfort: '12 of last 20' },
      global,
    })

    expect(wrapper.text()).toContain('+2.1')
    expect(wrapper.text()).toContain('Physical team')
    expect(wrapper.text()).toContain('12 of last 20')
    expect(wrapper.find('[title]').exists()).toBe(false)
  })

  it('carries no figure with no measured reason, never another kind of number', () => {
    const wrapper = mount(DraftSuggestionCard, {
      props: { ...props, lead: lead([]), tier: 'A' },
      global,
    })

    expect(wrapper.text()).not.toContain('%')
    expect(wrapper.text()).not.toContain('WR')
  })

  it('marks a thin card', () => {
    const wrapper = mount(DraftSuggestionCard, {
      props: { ...props, lead: lead([teamFit]), thin: true },
      global,
    })

    expect(wrapper.find('.badge').exists()).toBe(true)
  })
})

describe('DraftSuggestions', () => {
  const stubs = {
    ...global.stubs,
    DraftCommitButton: true,
    ChampionPortrait: true,
    UTooltip: { template: '<div><slot /></div>' },
    USwitch: true,
    UInput: true,
  }

  async function mountStrip(mode: 'pick' | 'ban') {
    const { ref } = await import('vue')
    vi.stubGlobal('ref', ref)
    vi.stubGlobal('useChampionStatics', () => ({ nameOf: (id: number) => (id === 103 ? 'Ahri' : 'Zed'), loadingOf: () => null, champions: ref(new Map()) }))
    vi.stubGlobal('useChampSelectActions', () => ({ writable: ref(true), kind: ref('pick'), hovered: ref(null) }))
    vi.stubGlobal('useDraftCardClick', () => ({ selects: () => false, status: () => null, click: () => {} }))
    vi.stubGlobal('useTierList', () => ({ entryOf: () => null, status: ref('ready') }))
    vi.stubGlobal('useDamageProfiles', () => ({ profileOf: () => null }))
    vi.stubGlobal('usePlayerRecord', () => ({ games: ref([game(103, true), game(103, false), game(64, true)]) }))
    const { default: DraftSuggestions } = await import('../app/components/draft/DraftSuggestions.vue')
    return mount(DraftSuggestions, {
      props: {
        mode,
        suggestions: [{ championId: 103, reasons: [teamFit], thin: false }, { championId: 238, reasons: [teamFit], thin: false }],
        hasPool: true,
        pending: false,
        position: 'MIDDLE',
        error: null,
        allies: [],
      },
      global: { stubs, components: { DraftSuggestionCard } },
    })
  }

  it('says the player\'s recent games on the picks they have played', async () => {
    const cards = (await mountStrip('pick')).findAll('.group')

    expect(cards[0]!.text()).toContain('2 of last 3')
    expect(cards[1]!.text()).not.toContain('of last')
  })

  it('says none on a ban', async () => {
    expect((await mountStrip('ban')).text()).not.toContain('of last')
  })
})
