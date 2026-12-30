import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope, ref } from 'vue'
import type { GameState } from '~/types/game'
import { sampleGame } from '~/utils/overlay-sample'
import { stubReactivity, stubUseState } from './nuxt-stubs'

/**
 * The in-game reads that name champions by the game's alias — the next item
 * and the starter — against stand-ins for Nuxt's auto-imports: each finds the
 * players' ids through `idOfAlias`, whatever case the game writes them in.
 */

const api = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('~/composables/useApi', () => ({ apiGet: api.get, apiPost: api.post }))

const ids: Record<string, number> = { aatrox: 266, vi: 254, ahri: 103, jinx: 222, thresh: 412, malphite: 54, viego: 234, orianna: 61, ezreal: 81, nautilus: 111 }

beforeEach(() => {
  vi.resetModules()
  vi.useFakeTimers()
  api.get.mockReset()
  api.post.mockReset()
  stubUseState()
  stubReactivity()
  vi.stubGlobal('onScopeDispose', () => {})
  vi.stubGlobal('apiPost', api.post)
  vi.stubGlobal('useChampionStatics', () => ({
    champions: ref(new Map(Object.values(ids).map(id => [id, { id }]))),
    idOfAlias: (alias: string) => ids[alias.toLowerCase()] ?? null,
  }))
  vi.stubGlobal('useStaticData', () => ({ items: ref({ 3340: { tags: ['Trinket'] }, 2003: { tags: ['Consumable'] }, 1056: { tags: ['Lane'] } }) }))
})

afterEach(() => {
  vi.useRealTimers()
})

describe('useNextItem', () => {
  it('asks for our champion\'s next item, with every player found by alias, once the inventory settles', async () => {
    api.post.mockResolvedValue({ slots: [] })
    const { useNextItem } = await import('~/composables/useNextItem')
    const game = ref<GameState | null>(sampleGame())
    game.value!.players.find(player => player.isMe)!.champion = 'AHRI'
    const { answer, failed } = effectScope().run(() => useNextItem(game))!

    await vi.advanceTimersByTimeAsync(600)

    expect(api.post).toHaveBeenCalledTimes(1)
    const [path, body] = api.post.mock.calls[0]!
    expect(path).toBe('/champions/103/next-item')
    expect(body.allies.map((ally: { championId: number }) => ally.championId)).toEqual([266, 254, 222, 412])
    expect(body.enemies).toHaveLength(5)
    expect(answer.value).toEqual({ slots: [] })
    expect(failed.value).toBe(false)
  })

  it('asks nothing for a champion it cannot name', async () => {
    const { useNextItem } = await import('~/composables/useNextItem')
    const game = ref<GameState | null>(sampleGame())
    game.value!.players.find(player => player.isMe)!.champion = 'NewChamp'
    const { answer } = effectScope().run(() => useNextItem(game))!

    await vi.advanceTimersByTimeAsync(600)

    expect(api.post).not.toHaveBeenCalled()
    expect(answer.value).toBeNull()
  })
})

describe('useStarter', () => {
  function freshGame() {
    const game = sampleGame()
    for (const player of game.players) player.items = player.isMe ? [{ itemId: 3340 } as never] : []
    return game
  }

  it('reads the draft\'s starter for our champion, found by alias', async () => {
    api.post.mockResolvedValue({ build: { starterItems: { itemIds: [1055, 2003] } } })
    const { useStarter } = await import('~/composables/useStarter')
    const { starter } = effectScope().run(() => useStarter(ref(freshGame())))!

    await vi.advanceTimersByTimeAsync(0)

    expect(api.post.mock.calls[0]?.[0]).toBe('/champions/103/composition-build')
    expect(starter.value?.itemIds).toEqual([1055, 2003])
  })

  const lane = (itemIds: number[]) => ({ builds: [{ core: { starterItems: { itemIds } } }] })

  it('shows the lane\'s starter while the draft\'s is out, then the draft\'s', async () => {
    let answerDraft!: (answer: unknown) => void
    api.post.mockReturnValue(new Promise(resolve => (answerDraft = resolve)))
    api.get.mockResolvedValue(lane([1056, 2003]))
    const { useStarter } = await import('~/composables/useStarter')
    const { starter } = effectScope().run(() => useStarter(ref(freshGame())))!

    await vi.advanceTimersByTimeAsync(0)
    expect(api.get.mock.calls[0]?.slice(0, 2)).toEqual(['/champions/103', { position: 'MIDDLE' }])
    expect(starter.value?.itemIds).toEqual([1056, 2003])

    answerDraft({ build: { starterItems: { itemIds: [1055, 2003] } } })
    await vi.advanceTimersByTimeAsync(0)
    expect(starter.value?.itemIds).toEqual([1055, 2003])
  })

  it('keeps the lane\'s starter when the draft\'s read fails', async () => {
    api.post.mockRejectedValue(new Error('timed out'))
    api.get.mockResolvedValue(lane([1056, 2003]))
    const { useStarter } = await import('~/composables/useStarter')
    const { starter } = effectScope().run(() => useStarter(ref(freshGame())))!

    await vi.advanceTimersByTimeAsync(0)

    expect(starter.value?.itemIds).toEqual([1056, 2003])
  })

  it('asks for the lane\'s again after a failure, until a starter is bought', async () => {
    api.post.mockRejectedValue(new Error('offline'))
    api.get.mockRejectedValue(new Error('offline'))
    const { useStarter } = await import('~/composables/useStarter')
    const game = ref(freshGame())
    const { starter } = effectScope().run(() => useStarter(game))!

    await vi.advanceTimersByTimeAsync(0)
    expect(starter.value).toBeNull()

    api.get.mockResolvedValue(lane([1056, 2003]))
    await vi.advanceTimersByTimeAsync(5_000)
    expect(starter.value?.itemIds).toEqual([1056, 2003])
    expect(api.get).toHaveBeenCalledTimes(2)

    game.value.players.find(player => player.isMe)!.items = [{ itemId: 1056 } as never]
    await vi.advanceTimersByTimeAsync(0)
    expect(starter.value).toBeNull()
  })

  it('stops asking once a starter is bought', async () => {
    api.post.mockRejectedValue(new Error('offline'))
    api.get.mockRejectedValue(new Error('offline'))
    const { useStarter } = await import('~/composables/useStarter')
    const game = ref(freshGame())
    effectScope().run(() => useStarter(game))

    await vi.advanceTimersByTimeAsync(0)
    game.value.players.find(player => player.isMe)!.items = [{ itemId: 1056 } as never]
    await vi.advanceTimersByTimeAsync(20_000)

    expect(api.get).toHaveBeenCalledTimes(1)
  })
})

describe('GameBoardPortrait', () => {
  it('draws a player from the game\'s alias, with their level and death timer', async () => {
    vi.stubGlobal('useChampionStatics', () => ({ nameOf: () => '', portraitOf: () => null, portraitOfAlias: (alias: string) => `portrait:${alias}` }))
    vi.stubGlobal('useStaticData', () => ({ summoners: ref({ 4: { iconUrl: 'https://cdn/SummonerFlash.png' } }), pending: ref(false) }))
    const { default: GameBoardPortrait } = await import('../app/components/game/GameBoardPortrait.vue')
    const live = { ...sampleGame().players[0]!, champion: 'FiddleSticks', championName: 'Fiddlesticks', level: 9, dead: true, respawnAt: 130.4, spells: [{ key: 'SummonerFlash', name: 'Flash' }] }

    const wrapper = mount(GameBoardPortrait, {
      props: { seat: { line: null, live, championId: 9, riotId: live.riotId, position: 'TOP', isMe: false }, clock: 100 },
      global: { stubs: { GameTooltipSummonerSpellIcon: { props: ['spell'], template: '<i :data-icon="spell?.iconUrl" />' } } },
    })

    expect(wrapper.get('img').attributes('src')).toBe('portrait:FiddleSticks')
    expect(wrapper.get('[data-icon]').attributes('data-icon')).toContain('SummonerFlash')
    expect(wrapper.text()).toContain('9')
    expect(wrapper.text()).toContain('31')
  })
})
