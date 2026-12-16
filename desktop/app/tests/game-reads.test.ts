import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, effectScope, ref, shallowRef, watch, type Ref } from 'vue'
import type { GameState } from '~/types/game'
import { sampleGame } from '~/utils/overlay-sample'

/**
 * The in-game reads that name champions by the game's alias — the next item
 * and the starter — against stand-ins for Nuxt's auto-imports: each finds the
 * players' ids through `idOfAlias`, whatever case the game writes them in.
 */

const api = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('~/composables/useApi', () => ({ apiGet: api.get, apiPost: api.post }))

const ids: Record<string, number> = { aatrox: 266, vi: 254, ahri: 103, jinx: 222, thresh: 412, malphite: 54, viego: 234, orianna: 61, ezreal: 81, nautilus: 111 }
let states: Map<string, Ref<unknown>>

beforeEach(() => {
  vi.resetModules()
  vi.useFakeTimers()
  states = new Map()
  api.get.mockReset()
  api.post.mockReset()
  vi.stubGlobal('useState', (key: string, init: () => unknown) => {
    if (!states.has(key)) states.set(key, ref(init()))
    return states.get(key)
  })
  vi.stubGlobal('ref', ref)
  vi.stubGlobal('shallowRef', shallowRef)
  vi.stubGlobal('computed', computed)
  vi.stubGlobal('watch', watch)
  vi.stubGlobal('onScopeDispose', () => {})
  vi.stubGlobal('apiPost', api.post)
  vi.stubGlobal('useChampionStatics', () => ({
    champions: ref(new Map(Object.values(ids).map(id => [id, { id }]))),
    idOfAlias: (alias: string) => ids[alias.toLowerCase()] ?? null,
  }))
  vi.stubGlobal('useStaticData', () => ({ items: ref({ 3340: { tags: ['Trinket'] }, 2003: { tags: ['Consumable'] } }) }))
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

  it('shows nothing when the starter cannot be read', async () => {
    api.post.mockRejectedValue(new Error('offline'))
    const { useStarter } = await import('~/composables/useStarter')
    const { starter } = effectScope().run(() => useStarter(ref(freshGame())))!

    await vi.advanceTimersByTimeAsync(0)

    expect(starter.value).toBeNull()
  })
})

describe('GamePlayerSide', () => {
  it('draws a player\'s portrait and intel from the game\'s alias', async () => {
    vi.stubGlobal('useChampionStatics', () => ({
      idOfAlias: (alias: string) => (alias.toLowerCase() === 'fiddlesticks' ? 9 : null),
      portraitOfAlias: (alias: string) => `portrait:${alias}`,
    }))
    vi.stubGlobal('useStaticData', () => ({ summoners: ref({}), pending: ref(false) }))
    const { default: GamePlayerSide } = await import('../app/components/game/GamePlayerSide.vue')
    const player = { ...sampleGame().players[0]!, champion: 'FiddleSticks', championName: 'Fiddlesticks', spells: [] }

    const wrapper = mount(GamePlayerSide, {
      props: { player, clock: 0 },
      global: { stubs: { GamePlayerIntel: { props: ['championId'], template: '<i :data-champion="championId" />' }, GameTooltipSummonerSpellIcon: true } },
    })

    expect(wrapper.get('img').attributes('src')).toBe('portrait:FiddleSticks')
    expect(wrapper.get('[data-champion]').attributes('data-champion')).toBe('9')
  })
})
