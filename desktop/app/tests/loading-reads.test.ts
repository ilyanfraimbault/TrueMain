import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, ref } from 'vue'
import GameBoard from '../app/components/game/GameBoard.vue'
import GameBoardPlayer from '../app/components/game/GameBoardPlayer.vue'
import GameBoardPortrait from '../app/components/game/GameBoardPortrait.vue'
import GameLaneEdge from '../app/components/game/GameLaneEdge.vue'
import GameLanes from '../app/components/game/GameLanes.vue'
import GameLoading from '../app/components/game/GameLoading.vue'
import GameMatchup from '../app/components/game/GameMatchup.vue'
import GameMatchupFigures from '../app/components/game/GameMatchupFigures.vue'
import GameMatchupGames from '../app/components/game/GameMatchupGames.vue'
import GameMatchupReasons from '../app/components/game/GameMatchupReasons.vue'
import GameRecentTiles from '../app/components/game/GameRecentTiles.vue'
import type { LoadingPlayer, LoadingStatus, RecentGame } from '~/types/loading'
import { readValue } from '~/types/loading'
import type { RankedQueue } from '~/types/record'
import { laneEdge } from '~/utils/lane-edge'
import { stubReactivity } from './nuxt-stubs'
import { FAILED, PENDING, form, hidden, known, laning, ok } from './loading-fixtures'

/**
 * The loading screen's reads as the board and the matchup under it draw them:
 * each one pending, read or failed, a hidden player with nothing read, and the
 * matchup following the row being pointed at.
 */

const NAMES: Record<number, string> = { 103: 'Ahri', 61: 'Orianna', 81: 'Ezreal', 266: 'Aatrox', 54: 'Malphite' }

const tooltip = { props: ['text'], template: '<div :data-tip="text"><slot /><slot name="content" /></div>' }
const global = {
  components: { GameBoard, GameBoardPlayer, GameBoardPortrait, GameLaneEdge, GameLanes, GameMatchup, GameMatchupFigures, GameMatchupGames, GameMatchupReasons, GameRecentTiles },
  stubs: {
    USkeleton: { template: '<span data-skeleton />' },
    UTooltip: tooltip,
    GameTooltipSurface: { template: '<div class="tip"><slot /></div>' },
    GameTooltipSummonerSpellIcon: true,
    UIcon: true,
    RankIcon: true,
    TruemainMark: true,
  },
}

const recent = (championId: number, results: string): RecentGame[] => [...results].map((result, index) =>
  ({ championId, position: 'MIDDLE', win: result === 'W', kills: index + 1, deaths: 2, assists: 3, playedAt: Date.now() - (index + 1) * 3_600_000 }))
const rank = (overrides: Partial<RankedQueue> = {}): RankedQueue =>
  ({ queueType: 'RANKED_SOLO_5x5', tier: 'EMERALD', division: 'II', leaguePoints: 63, wins: 48, losses: 41, isProvisional: false, provisionalGamesRemaining: 0, ...overrides })

beforeEach(() => {
  stubReactivity()
  vi.stubGlobal('useChampionStatics', () => ({ nameOf: (id: number) => NAMES[id] ?? '', portraitOf: (id: number) => `portrait:${id}`, portraitOfAlias: () => null }))
  vi.stubGlobal('useStaticData', () => ({ summoners: ref({}), pending: ref(false) }))
  vi.stubGlobal('useTruemainMarkOf', () => () => null)
  vi.stubGlobal('useLaneEdges', () => computed(() => new Map([
    ['MIDDLE', laneEdge('MIDDLE', { games: 1027, wins: 544 }, laning(10, 7, 640), laning(2, 0, -900))],
    ['TOP', laneEdge('TOP', null, null, laning(10, 9, 900))],
    ['UTILITY', laneEdge('UTILITY', null, null, null)],
  ])))
})

afterEach(() => vi.unstubAllGlobals())

const screen = (players: LoadingPlayer[], status: LoadingStatus = 'reading') =>
  mount(GameLoading, { props: { view: { status, players, platformId: 'EUW1' } }, global })

const me = known({ isMe: true, form: ok(form({ championGames: 14, championWins: 9, recent: recent(103, 'WWL') })), rank: ok(rank()), laning: ok(laning(10, 7, 640)) })
const opponent = known({ riotId: 'Wrenfield#FR1', team: 'CHAOS', championId: 61, form: ok(form({ championGames: 2, positions: [{ position: 'JUNGLE', games: 14 }, { position: 'MIDDLE', games: 1 }], recent: recent(61, 'LL') })), rank: ok(rank({ tier: 'NONE' })), laning: ok(laning(2, 0, -900)) })
const row = (player: LoadingPlayer) => screen([player], 'done').get('li')

describe('the board', () => {
  it('draws who each player is, how they do on the champion and their last games as champions', () => {
    const board = screen([me, opponent]).getComponent(GameBoard)
    expect(board.text()).toContain('Emerald II')
    expect(board.text()).toContain('64%')
    expect(board.text()).toContain('14 games')
    expect(board.text()).toContain('Placements')
    expect(board.get('[data-tip^="Usually Jungle"]').text()).toBe('Autofill')
    const [ours, theirs] = board.findAllComponents(GameRecentTiles)
    // The newest game sits next to the lane on both sides.
    expect(ours!.findAll('[role="img"]').map(tile => tile.attributes('aria-label'))).toEqual(['Ahri, Defeat, 3 / 2 / 3', 'Ahri, Victory, 2 / 2 / 3', 'Ahri, Victory, 1 / 2 / 3'])
    expect(theirs!.findAll('[role="img"]')[0]!.attributes('aria-label')).toBe('Orianna, Defeat, 1 / 2 / 3')
  })

  it('tells a pending, a failed, an unranked and a first-time player apart', () => {
    expect(row(known()).findAll('[data-skeleton]')).toHaveLength(3)
    const failed = row(known({ form: FAILED, rank: FAILED, laning: FAILED }))
    expect(failed.text()).toContain('History unavailable')
    expect(failed.findAll('[data-skeleton]')).toHaveLength(0)
    const fresh = row(known({ form: ok(form()), rank: ok(null) }))
    expect(fresh.text()).toContain('First time')
    expect(fresh.text()).toContain('Unranked')
  })

  it('draws a hidden player as anonymous with nothing pending', () => {
    const line = row(hidden())
    expect(line.text()).toContain('Anonymous')
    expect(line.findAll('[data-skeleton]')).toHaveLength(0)
  })

  it('names a player by their game name, and by their champion when the game gave no Riot ID', () => {
    expect(row(known({ riotId: 'Read#EUW' })).get('.truncate').text()).toBe('Read')
    expect(row(known({ riotId: '' })).get('.truncate').text()).toBe('Ahri')
  })

  it('tones the win rate from the printed percent: even is neutral, winning marked, losing dimmed', () => {
    const tone = (championWins: number, printed: string) =>
      row(known({ form: ok(form({ championGames: 4, championWins })) })).findAll('span').find(span => span.text() === printed)?.classes()
    expect(tone(2, '50%')).toContain('text-muted')
    expect(tone(3, '75%')).toContain('text-highlighted')
    expect(tone(1, '25%')).toContain('text-dimmed')
  })

  it('counts the players still being read, and stops once the reads are over', () => {
    expect(screen([me, known({ team: 'CHAOS' })]).text()).toContain('Reading 1 more player')
    expect(screen([me, opponent]).text()).not.toContain('Reading')
  })
})

describe('the matchup', () => {
  const top = [known({ position: 'TOP', riotId: 'Harrowgate#1', championId: 266 }), known({ position: 'TOP', team: 'CHAOS', riotId: 'Solenne#1', championId: 54, form: FAILED, laning: FAILED })]

  it('shows our lane, and what its chance is made of', () => {
    const matchup = screen([me, opponent]).getComponent(GameMatchup)
    expect(matchup.get('h2').text()).toBe('Ahri vs Orianna')
    expect(matchup.text()).toContain('Your lane')
    expect(matchup.text()).toMatch(/Why \d+% for Ahri/)
    expect(matchup.text()).toContain('Matchup, 1,027 games')
    expect(matchup.text()).toContain('Me, 7W 3L on Ahri')
    expect(matchup.text()).toContain('+640')
  })

  it('follows the row being pointed at or focused, and comes back to ours', async () => {
    const wrapper = screen([me, opponent, ...top])
    const title = () => wrapper.getComponent(GameMatchup).get('h2').text()
    const first = wrapper.getComponent(GameBoard).findAll('li')[0]!

    await first.trigger('mouseenter')
    expect(title()).toBe('Aatrox vs Malphite')
    expect(wrapper.getComponent(GameMatchup).text()).toContain('for Malphite')
    expect(wrapper.getComponent(GameMatchup).text()).toContain('The client could not read their history.')
    await wrapper.getComponent(GameBoard).get('ul').trigger('mouseleave')
    expect(title()).toBe('Ahri vs Orianna')

    await first.trigger('focusin')
    expect(title()).toBe('Aatrox vs Malphite')
    await first.trigger('focusout')
    expect(title()).toBe('Ahri vs Orianna')
  })

  it('says an anonymous player has nothing read, and an even lane is even', () => {
    const text = screen([known({ position: 'UTILITY', isMe: true }), hidden({ position: 'UTILITY' })]).getComponent(GameMatchup).text()
    expect(text).toContain('hides their name')
    expect(text).toContain('Why the lane is even')
    expect(text).toContain('Starts even, no matchup data')
  })

  it('is left out of a queue without roles', () => {
    expect(screen([known({ position: '', isMe: true }), hidden({ position: '' })]).findComponent(GameMatchup).exists()).toBe(false)
  })
})

describe('readValue', () => {
  it('is the value once read, else null', () => {
    expect(readValue({ state: 'ok', value: 3 })).toBe(3)
    expect(readValue(PENDING)).toBeNull()
    expect(readValue(FAILED)).toBeNull()
  })
})
