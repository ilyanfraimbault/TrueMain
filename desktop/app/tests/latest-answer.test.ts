import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope, onScopeDispose, ref, type Ref } from 'vue'
import type { GameState } from '~/types/game'
import type { DraftState } from '~/types/lcu'
import { sampleGame } from '~/utils/overlay-sample'
import { stubReactivity, stubUseState } from './nuxt-stubs'

/**
 * The reads champion select and the game re-ask faster than the API answers:
 * an answer that comes back after a newer request was sent is dropped, and
 * the newer one's is kept, whichever lands first.
 */

const api = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('~/composables/useApi', () => ({ apiGet: api.get, apiPost: api.post }))

const ids: Record<string, number> = { aatrox: 266, vi: 254, ahri: 103, jinx: 222, thresh: 412, malphite: 54, viego: 234, orianna: 61, ezreal: 81, nautilus: 111 }
let states: Map<string, Ref<unknown>>

/** A request that answers when the test says so. */
function deferred() {
  let resolve: (value: unknown) => void = () => {}
  let reject: (error: unknown) => void = () => {}
  const promise = new Promise((ok, fail) => {
    resolve = ok
    reject = fail
  })
  return { promise, resolve, reject }
}

/** Answers the API calls in the order they were made, each when the test resolves it. */
function heldCalls(mock: typeof api.post) {
  const calls: ReturnType<typeof deferred>[] = []
  mock.mockImplementation(() => {
    const call = deferred()
    calls.push(call)
    return call.promise
  })
  return calls
}

beforeEach(() => {
  vi.resetModules()
  vi.useFakeTimers()
  api.get.mockReset()
  api.post.mockReset()
  states = stubUseState()
  stubReactivity()
  vi.stubGlobal('onScopeDispose', onScopeDispose)
  vi.stubGlobal('toValue', (value: unknown) => (typeof value === 'function' ? value() : (value as Ref<unknown>)?.value ?? value))
  vi.stubGlobal('apiGet', api.get)
  vi.stubGlobal('apiPost', api.post)
  vi.stubGlobal('useChampionStatics', () => ({
    champions: ref(new Map(Object.values(ids).map(id => [id, { id }]))),
    idOfAlias: (alias: string) => ids[alias.toLowerCase()] ?? null,
  }))
  vi.stubGlobal('useStaticData', () => ({ items: ref({ 3340: { tags: ['Trinket'] }, 2003: { tags: ['Consumable'] }, 1055: { tags: ['Lane'] } }) }))
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

const draft = (fields: Partial<DraftState> = {}): DraftState => ({
  myPosition: 'MIDDLE',
  myChampion: null,
  myChampionLocked: false,
  allyChampions: [],
  enemyChampions: [],
  myTeam: [],
  allyBans: [],
  enemyBans: [],
  secondsLeft: 30,
  timerPhase: 'BAN_PICK',
  myAction: null,
  myNextAction: null,
  turnsUntilMyAction: null,
  ...fields,
})

describe('useNextItem', () => {
  it('keeps the answer to the newest inventory, not an older one landing last', async () => {
    const calls = heldCalls(api.post)
    const { useNextItem } = await import('~/composables/useNextItem')
    const game = ref<GameState | null>(sampleGame())
    const { answer, pending, failed } = effectScope().run(() => useNextItem(game))!

    await vi.advanceTimersByTimeAsync(0)
    game.value = { ...game.value!, players: game.value!.players.map(player => (player.isMe ? { ...player, items: [...player.items, { itemId: 1055 } as never] } : player)) }
    await vi.advanceTimersByTimeAsync(600)
    expect(calls).toHaveLength(2)

    calls[1]!.resolve({ slots: ['newer'] })
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.reject(new Error('offline'))
    await vi.advanceTimersByTimeAsync(0)

    expect(answer.value).toEqual({ slots: ['newer'] })
    expect(failed.value).toBe(false)
    expect(pending.value).toBe(false)
  })

  it('says a read failed while keeping the last answer', async () => {
    api.post.mockResolvedValueOnce({ slots: ['first'] }).mockRejectedValueOnce(new Error('offline'))
    const { useNextItem } = await import('~/composables/useNextItem')
    const game = ref<GameState | null>(sampleGame())
    const { answer, failed } = effectScope().run(() => useNextItem(game))!

    await vi.advanceTimersByTimeAsync(0)
    game.value = { ...game.value!, players: game.value!.players.map(player => (player.isMe ? { ...player, items: [] } : player)) }
    await vi.advanceTimersByTimeAsync(600)

    expect(answer.value).toEqual({ slots: ['first'] })
    expect(failed.value).toBe(true)
  })
})

describe('useStarter', () => {
  function freshGame(enemy = 'Viego') {
    const game = sampleGame()
    for (const player of game.players) player.items = player.isMe ? [{ itemId: 3340 } as never] : []
    const opponent = game.players.find(player => !player.isMe && player.team !== game.players.find(me => me.isMe)!.team)!
    opponent.champion = enemy
    return game
  }

  it('keeps the starter of the newest draft, not an older one landing last', async () => {
    const calls = heldCalls(api.post)
    const { useStarter } = await import('~/composables/useStarter')
    const game = ref(freshGame())
    const { starter } = effectScope().run(() => useStarter(game))!

    await vi.advanceTimersByTimeAsync(0)
    game.value = freshGame('Orianna')
    await vi.advanceTimersByTimeAsync(0)
    expect(calls).toHaveLength(2)

    calls[1]!.resolve({ build: { starterItems: { itemIds: [1056] } } })
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.resolve({ build: { starterItems: { itemIds: [1055] } } })
    await vi.advanceTimersByTimeAsync(0)

    expect(starter.value?.itemIds).toEqual([1056])
    expect(api.post.mock.calls.map(([, , , options]) => options.signal.aborted)).toEqual([true, false])
  })

  it('gives up the lane\'s read once a starter is bought', async () => {
    heldCalls(api.post)
    const lanes = heldCalls(api.get)
    const { useStarter } = await import('~/composables/useStarter')
    const game = ref(freshGame())
    const { starter } = effectScope().run(() => useStarter(game))!

    await vi.advanceTimersByTimeAsync(0)
    expect(lanes).toHaveLength(1)
    game.value = { ...game.value, players: game.value.players.map(player => (player.isMe ? { ...player, items: [{ itemId: 1055 } as never] } : player)) }
    await vi.advanceTimersByTimeAsync(0)
    lanes[0]!.resolve({ builds: [{ core: { starterItems: { itemIds: [1056] } } }] })
    await vi.advanceTimersByTimeAsync(0)

    expect(api.get.mock.calls[0]![2].signal.aborted).toBe(true)
    expect(starter.value).toBeNull()
  })

  it('shows no starter for an empty basket', async () => {
    api.post.mockResolvedValue({ matchupRequested: true, matchupFound: false, build: { starterItems: null } })
    api.get.mockResolvedValue({ builds: [{ core: { starterItems: { itemIds: [] } } }] })
    const { useStarter } = await import('~/composables/useStarter')
    const { starter } = effectScope().run(() => useStarter(ref(freshGame())))!

    await vi.advanceTimersByTimeAsync(0)

    expect(starter.value).toBeNull()
  })
})

describe('useDraftItemAdvice', () => {
  const subjectAgainst = (enemy: number) => ({ championId: 103, request: { position: 'MIDDLE', allies: [], enemies: [{ championId: enemy, position: 'MIDDLE' }] } })
  const push = (itemId: number) => ({ candidates: [{ itemId, share: 0.4, baseShare: 0.1, reasons: [{ axis: 'EnemyMagicDamage', bucket: 'High' }] }] })

  it('keeps the advice for the newest draft, not an older one landing last', async () => {
    const calls = heldCalls(api.post)
    const { useDraftItemAdvice } = await import('~/composables/useDraftItemAdvice')
    const subject = ref<unknown>(subjectAgainst(7))
    const { pushes, pending } = effectScope().run(() => useDraftItemAdvice(subject as never))!

    await vi.advanceTimersByTimeAsync(400)
    subject.value = subjectAgainst(8)
    await vi.advanceTimersByTimeAsync(400)
    expect(calls).toHaveLength(2)

    calls[1]!.resolve({ boots: push(3111), build: null })
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.resolve({ boots: push(3020), build: push(3089) })
    await vi.advanceTimersByTimeAsync(0)

    expect(pushes.value.map(entry => entry.itemId)).toEqual([3111])
    expect(pending.value).toBe(false)
  })

  it('shows no advice when the newest read fails', async () => {
    api.post.mockResolvedValueOnce({ boots: push(3020), build: null }).mockRejectedValueOnce(new Error('offline'))
    const { useDraftItemAdvice } = await import('~/composables/useDraftItemAdvice')
    const subject = ref<unknown>(subjectAgainst(7))
    const { pushes } = effectScope().run(() => useDraftItemAdvice(subject as never))!

    await vi.advanceTimersByTimeAsync(400)
    expect(pushes.value).toHaveLength(1)
    subject.value = subjectAgainst(8)
    await vi.advanceTimersByTimeAsync(400)

    expect(pushes.value).toEqual([])
  })

  it('drops the answer for a draft left during the settle window', async () => {
    const calls = heldCalls(api.post)
    const { useDraftItemAdvice } = await import('~/composables/useDraftItemAdvice')
    const subject = ref<unknown>(subjectAgainst(7))
    const { pushes, pending } = effectScope().run(() => useDraftItemAdvice(subject as never))!

    await vi.advanceTimersByTimeAsync(400)
    subject.value = null
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.resolve({ boots: push(3020), build: push(3089) })
    await vi.advanceTimersByTimeAsync(0)

    expect(pushes.value).toEqual([])
    expect(pending.value).toBe(false)
  })
})

describe('useDraftBans', () => {
  it('keeps the bans for the newest draft, not an older one landing last', async () => {
    const calls = heldCalls(api.post)
    const { useDraftBans } = await import('~/composables/useDraftBans')
    const state = ref(draft())
    const { bans, pending, error } = effectScope().run(() => useDraftBans(state, ref([103]), ref(true)))!

    await vi.advanceTimersByTimeAsync(120)
    state.value = draft({ enemyChampions: [7] })
    await vi.advanceTimersByTimeAsync(120)
    expect(calls).toHaveLength(2)

    calls[1]!.resolve({ suggestions: ['newer'] })
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.reject(new Error('offline'))
    await vi.advanceTimersByTimeAsync(0)

    expect(bans.value).toEqual({ suggestions: ['newer'] })
    expect(error.value).toBeNull()
    expect(pending.value).toBe(false)
  })

  it('aborts the request a newer draft superseded', async () => {
    heldCalls(api.post)
    const { useDraftBans } = await import('~/composables/useDraftBans')
    const state = ref(draft())
    effectScope().run(() => useDraftBans(state, ref([103]), ref(true)))

    await vi.advanceTimersByTimeAsync(120)
    state.value = draft({ enemyChampions: [7] })
    await vi.advanceTimersByTimeAsync(120)

    const signals = api.post.mock.calls.map(([, , , options]) => (options as { signal: AbortSignal }).signal)
    expect(signals.map(signal => signal.aborted)).toEqual([true, false])
  })

  it('drops the answer still out once the ban turn is over', async () => {
    const calls = heldCalls(api.post)
    const { useDraftBans } = await import('~/composables/useDraftBans')
    const active = ref(true)
    const { bans, pending } = effectScope().run(() => useDraftBans(ref(draft()), ref([103]), active))!

    await vi.advanceTimersByTimeAsync(120)
    active.value = false
    await vi.advanceTimersByTimeAsync(120)
    calls[0]!.resolve({ suggestions: ['late'] })
    await vi.advanceTimersByTimeAsync(0)

    expect(bans.value).toBeNull()
    expect(pending.value).toBe(false)
  })

  it('says why the newest read failed', async () => {
    api.post.mockRejectedValue(new Error('offline'))
    const { useDraftBans } = await import('~/composables/useDraftBans')
    const { error, pending } = effectScope().run(() => useDraftBans(ref(draft()), ref([103]), ref(true)))!

    await vi.advanceTimersByTimeAsync(120)

    expect(error.value).toBe('Error: offline')
    expect(pending.value).toBe(false)
  })
})

describe('useDraftRecommendation', () => {
  const answer = (championId: number) => ({ enemyLanes: [], candidates: [{ championId, score: 1 }] })

  it('keeps the recommendation for the newest draft, not an older one landing last', async () => {
    const calls = heldCalls(api.post)
    const { useDraftRecommendation } = await import('~/composables/useDraftRecommendation')
    const state = ref(draft())
    const { recommendation, pending, error } = effectScope().run(() => useDraftRecommendation(state, ref({}), ref([103])))!

    await vi.advanceTimersByTimeAsync(120)
    state.value = draft({ enemyChampions: [7] })
    await vi.advanceTimersByTimeAsync(120)
    expect(calls).toHaveLength(2)

    calls[1]!.resolve(answer(61))
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.reject(new Error('offline'))
    await vi.advanceTimersByTimeAsync(0)

    expect(recommendation.value?.candidates.map(candidate => candidate.championId)).toEqual([61])
    expect(error.value).toBeNull()
    expect(pending.value).toBe(false)
  })

  it('says why the newest read failed', async () => {
    api.post.mockRejectedValue(new Error('offline'))
    const { useDraftRecommendation } = await import('~/composables/useDraftRecommendation')
    const { error, pending } = effectScope().run(() => useDraftRecommendation(ref(draft()), ref({}), ref([103])))!

    await vi.advanceTimersByTimeAsync(120)

    expect(error.value).toBe('Error: offline')
    expect(pending.value).toBe(false)
  })
})

describe('useTruemainMarks', () => {
  const known = (riotId: string, championId: number) => ({ kind: 'known', riotId, championId, team: 'ORDER', position: 'MIDDLE', isMe: false })
  const mark = (riotId: string) => ({ riotId, nameTag: riotId, championId: 103, championMatches: 9, totalMatches: 10, playRate: 0.9, isOtp: true, masteryPoints: null })

  it('keeps the marks of the newest roster, not an older one landing last', async () => {
    const calls = heldCalls(api.get)
    const { useTruemainMarks } = await import('~/composables/useTruemainMarks')
    const view = ref({ platformId: 'EUW1', players: [known('A#1', 103)] })
    effectScope().run(() => useTruemainMarks(view as never))

    view.value = { platformId: 'EUW1', players: [known('A#1', 103), known('B#1', 103)] }
    await vi.advanceTimersByTimeAsync(0)
    expect(calls).toHaveLength(2)

    calls[1]!.resolve({ players: [mark('B#1')] })
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.resolve({ players: [mark('A#1')] })
    await vi.advanceTimersByTimeAsync(0)

    expect((states.get('truemain-marks')!.value as { marks: { riotId: string }[] }).marks.map(entry => entry.riotId)).toEqual(['B#1'])
    expect(api.get.mock.calls.map(([, , options]) => options.signal.aborted)).toEqual([true, false])
  })

  it('gives up the lookup in flight once the game is over, and starts the next one afresh', async () => {
    const calls = heldCalls(api.get)
    const { useTruemainMarks } = await import('~/composables/useTruemainMarks')
    const view = ref({ platformId: 'EUW1', players: [known('A#1', 103)] })
    effectScope().run(() => useTruemainMarks(view as never))

    view.value = { platformId: 'EUW1', players: [] }
    await vi.advanceTimersByTimeAsync(0)
    calls[0]!.resolve({ players: [mark('A#1')] })
    await vi.advanceTimersByTimeAsync(0)

    expect(api.get.mock.calls[0]![2].signal.aborted).toBe(true)
    expect(states.get('truemain-marks')!.value).toEqual({ asked: [], marks: [] })
  })

  it('keeps the marks it has when a lookup fails', async () => {
    api.get.mockResolvedValueOnce({ players: [mark('A#1')] }).mockRejectedValueOnce(new Error('offline'))
    const { useTruemainMarks } = await import('~/composables/useTruemainMarks')
    const view = ref({ platformId: 'EUW1', players: [known('A#1', 103)] })
    effectScope().run(() => useTruemainMarks(view as never))
    await vi.advanceTimersByTimeAsync(0)

    view.value = { platformId: 'EUW1', players: [known('A#1', 103), known('B#1', 103)] }
    await vi.advanceTimersByTimeAsync(0)

    expect((states.get('truemain-marks')!.value as { marks: { riotId: string }[] }).marks.map(entry => entry.riotId)).toEqual(['A#1'])
  })

  it('still keeps an answer landing after the page that asked is gone', async () => {
    const calls = heldCalls(api.get)
    const { useTruemainMarks } = await import('~/composables/useTruemainMarks')
    const scope = effectScope()
    scope.run(() => useTruemainMarks(ref({ platformId: 'EUW1', players: [known('A#1', 103)] }) as never))

    scope.stop()
    calls[0]!.resolve({ players: [mark('A#1')] })
    await vi.advanceTimersByTimeAsync(0)

    expect((states.get('truemain-marks')!.value as { marks: unknown[] }).marks).toHaveLength(1)
  })
})
