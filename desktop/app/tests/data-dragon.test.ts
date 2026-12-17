import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ref, watch, type Ref } from 'vue'

/**
 * The app's one Data Dragon loader (`utils/data-dragon.ts`), the `/static/*`
 * answers built on it, and the statics composables reading through it, against
 * a stand-in `$fetch` that serves a tiny Data Dragon.
 */

const DD = 'https://ddragon.leagueoflegends.com/cdn'

const champions = {
  data: {
    Ahri: { id: 'Ahri', key: '103', name: 'Ahri', image: { full: 'Ahri.png' } },
    Fiddlesticks: { id: 'Fiddlesticks', key: '9', name: 'Fiddlesticks', image: { full: 'Fiddlesticks.png' } },
    // An alternate-mode id the champion list leaves out, as the site's does.
    Ghost: { id: 'Ghost', key: '99999', name: 'Ghost', image: { full: 'Ghost.png' } },
  },
}
const items = { data: { 3157: { name: 'Zhonya\'s Hourglass', image: { full: '3157.png' }, gold: { total: 3250 }, from: ['1058', '3108'], maps: { 11: true, 12: false } } } }
const summoners = { data: { SummonerFlash: { key: '4', name: 'Flash', image: { full: 'SummonerFlash.png' }, cooldown: [300] } } }
const ahriDetail = {
  data: { Ahri: { partype: 'Mana', spells: ['Q', 'W', 'E', 'R'].map(slot => ({ name: `Ahri ${slot}`, image: { full: `Ahri${slot}.png` }, costType: '{{ abilityresourcename }}' })) } },
}
const perks = [{ id: 8112, name: 'Electrocute', iconPath: '/lol-game-data/assets/v1/perk-images/Electrocute.png' }]
const perkStyles = { styles: [{ id: 8100, name: 'Domination', iconPath: '/lol-game-data/assets/v1/Domination.png', slots: [{ type: 'k', perks: [8112] }] }] }

const fetch = vi.fn()
let states: Map<string, Ref<unknown>>

function serve(url: string): unknown {
  if (url.endsWith('/api/versions.json')) return ['16.2.1', '16.1.3', '16.1.1']
  if (url.endsWith('/data/en_US/champion.json')) return champions
  if (url.endsWith('/data/en_US/item.json')) return items
  if (url.endsWith('/data/en_US/summoner.json')) return summoners
  if (url.endsWith('/data/en_US/champion/Ahri.json')) return ahriDetail
  if (url.endsWith('/v1/perks.json')) return perks
  if (url.endsWith('/v1/perkstyles.json')) return perkStyles
  throw new Error(`404 ${url}`)
}

const flush = () => new Promise(resolve => setTimeout(resolve, 0))

beforeEach(() => {
  vi.resetModules()
  states = new Map()
  fetch.mockReset()
  fetch.mockImplementation(async (url: string) => serve(url))
  vi.stubGlobal('$fetch', fetch)
  vi.stubGlobal('useState', (key: string, init: () => unknown) => {
    if (!states.has(key)) states.set(key, ref(init()))
    return states.get(key)
  })
  vi.stubGlobal('onMounted', (run: () => unknown) => void run())
  vi.stubGlobal('watch', watch)
})

describe('the Data Dragon loader', () => {
  it('fetches each file once and shares the answer', async () => {
    const { ddragonVersions, ddragonChampions } = await import('~/utils/data-dragon')

    const [first, second] = await Promise.all([ddragonVersions(), ddragonVersions()])
    await ddragonChampions('16.2.1')
    await ddragonChampions('16.2.1')

    expect(first).toBe(second)
    expect(fetch).toHaveBeenCalledTimes(2)
    expect(fetch).toHaveBeenCalledWith(`${DD}/16.2.1/data/en_US/champion.json`)
  })

  it('forgets a failed fetch, so the next ask tries again', async () => {
    fetch.mockRejectedValueOnce(new Error('offline'))
    const { ddragonVersions } = await import('~/utils/data-dragon')

    await expect(ddragonVersions()).rejects.toThrow('offline')
    await expect(ddragonVersions()).resolves.toEqual(['16.2.1', '16.1.3', '16.1.1'])
    expect(fetch).toHaveBeenCalledTimes(2)
  })

  it('resolves a patch to the newest matching version, and anything else to the latest', async () => {
    const { resolveDdragonVersion } = await import('~/utils/data-dragon')

    expect(await resolveDdragonVersion('16.1')).toBe('16.1.3')
    // The site's pick: the newest build of the patch's major.minor.
    expect(await resolveDdragonVersion('16.1.1')).toBe('16.1.3')
    expect(await resolveDdragonVersion('9.9')).toBe('16.2.1')
    expect(await resolveDdragonVersion(undefined)).toBe('16.2.1')
    expect(await resolveDdragonVersion(['16.1'])).toBe('16.2.1')
    expect(await resolveDdragonVersion('16')).toBe('16.2.1')
    expect(await resolveDdragonVersion('../16.1')).toBe('16.2.1')
  })

  it('fails on an empty version list rather than reading an undefined version', async () => {
    fetch.mockImplementation(async (url: string) => (url.endsWith('/api/versions.json') ? [] : serve(url)))
    const { resolveDdragonVersion } = await import('~/utils/data-dragon')

    await expect(resolveDdragonVersion('16.1')).rejects.toThrow('no versions')
  })

  it('shapes items, summoner spells, a champion and the rune tree', async () => {
    const { ddragonChampionStatic, ddragonItems, ddragonSummoners, runeTreeOf } = await import('~/utils/data-dragon')

    expect((await ddragonItems('16.2.1'))[3157]).toMatchObject({ id: 3157, totalGold: 3250, iconUrl: `${DD}/16.2.1/img/item/3157.png` })
    expect((await ddragonSummoners('16.2.1'))[4]).toMatchObject({ id: 4, name: 'Flash', cooldown: 300 })
    const ahri = (await ddragonChampionStatic('16.2.1', 103))!
    expect(ahri).toMatchObject({ championName: 'Ahri', partype: 'Mana', championIconUrl: `${DD}/16.2.1/img/champion/Ahri.png` })
    expect(Object.keys(ahri.championSpells)).toEqual(['Q', 'W', 'E', 'R'])
    expect(await ddragonChampionStatic('16.2.1', 4242)).toBeNull()
    const tree = await runeTreeOf('16.2')
    expect(tree.styles[0]).toMatchObject({ styleId: 8100, keystones: [8112] })
    expect(fetch).toHaveBeenCalledWith('https://raw.communitydragon.org/16.2/plugins/rcp-be-lol-game-data/global/default/v1/perks.json')
    await runeTreeOf(null)
    expect(fetch).toHaveBeenCalledWith('https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/v1/perks.json')
  })

  it('falls back to Community Dragon\'s latest rune tree when the patch\'s is not published yet', async () => {
    fetch.mockImplementation(async (url: string) => {
      if (url.includes('communitydragon.org/16.3/')) throw new Error('404')
      return serve(url)
    })
    const { runeTreeOf } = await import('~/utils/data-dragon')

    expect((await runeTreeOf('16.3')).styles[0]?.iconUrl).toBe('https://raw.communitydragon.org/latest/plugins/rcp-be-lol-game-data/global/default/v1/domination.png')
  })

  it('throws when Community Dragon\'s latest rune tree fails too', async () => {
    fetch.mockImplementation(async (url: string) => {
      if (url.includes('communitydragon.org')) throw new Error('offline')
      return serve(url)
    })
    const { runeTreeOf } = await import('~/utils/data-dragon')

    await expect(runeTreeOf('16.3')).rejects.toThrow('offline')
    await expect(runeTreeOf(null)).rejects.toThrow('offline')
  })
})

describe('the /static/* answers', () => {
  it('answers every static path in the site\'s shape, and leaves the others to the API', async () => {
    const { answerStaticEndpoint } = await import('~/utils/static-endpoints')

    expect(await answerStaticEndpoint('/static/versions', {})).toEqual(['16.2.1', '16.1.3', '16.1.1'])
    expect(await answerStaticEndpoint('/static/champions', { patch: '16.1' })).toEqual([
      { championId: 103, name: 'Ahri', iconUrl: `${DD}/16.1.3/img/champion/Ahri.png` },
      { championId: 9, name: 'Fiddlesticks', iconUrl: `${DD}/16.1.3/img/champion/Fiddlesticks.png` },
    ])
    expect(await answerStaticEndpoint('/static/items', {})).toMatchObject({ 3157: { from: [1058, 3108], maps: [11] } })
    expect(await answerStaticEndpoint('/static/summoner-spells', {})).toHaveProperty('4')
    expect(await answerStaticEndpoint('/static/rune-tree', { patch: '' })).toHaveProperty('styles')
    await answerStaticEndpoint('/static/rune-tree', { patch: '16.1.3' })
    expect(fetch).toHaveBeenCalledWith('https://raw.communitydragon.org/16.1/plugins/rcp-be-lol-game-data/global/default/v1/perks.json')
    expect(await answerStaticEndpoint('/static/103', {})).toMatchObject({ championName: 'Ahri', partype: 'Mana' })
    expect(await answerStaticEndpoint('/static/4242', {})).toEqual({ championName: null, championIconUrl: null, championSpells: {}, partype: '' })
    expect(await answerStaticEndpoint('/champions/103/builds', {})).toBeUndefined()
  })
})

describe('useChampionStatics', () => {
  it('finds a champion by the game\'s alias whatever its case, and its portrait', async () => {
    const { useChampionStatics } = await import('~/composables/useChampionStatics')
    const statics = useChampionStatics()
    await vi.waitFor(() => expect(statics.loaded.value).toBe(true))

    expect(statics.patch.value).toBe('16.2.1')
    expect(statics.idOfAlias('FiddleSticks')).toBe(9)
    expect(statics.idOfAlias('Nobody')).toBeNull()
    expect(statics.portraitOfAlias('FiddleSticks')).toBe(`${DD}/16.2.1/img/champion/Fiddlesticks.png`)
    // Unknown to Data Dragon: the game's own spelling, still on the patch.
    expect(statics.portraitOfAlias('NewChamp')).toBe(`${DD}/16.2.1/img/champion/NewChamp.png`)
    expect(statics.aliasOf(103)).toBe('Ahri')
    expect(statics.splashOf(103)).toBe(`${DD}/img/champion/splash/Ahri_0.jpg`)
    expect(statics.loadingOf(103)).toBe(`${DD}/img/champion/loading/Ahri_0.jpg`)
    expect(statics.splashOf(1)).toBeNull()
    expect(statics.loadingOf(1)).toBeNull()
    expect(statics.portraitOf(1)).toBeNull()
  })

  it('degrades to no portraits when Data Dragon cannot be reached', async () => {
    fetch.mockRejectedValue(new Error('offline'))
    const { useChampionStatics } = await import('~/composables/useChampionStatics')
    const statics = useChampionStatics()
    await flush()

    expect(statics.loaded.value).toBe(false)
    expect(statics.idOfAlias('Ahri')).toBeNull()
    expect(statics.portraitOfAlias('Ahri')).toBeNull()
  })
})

describe('useStaticData', () => {
  beforeEach(async () => {
    const { useChampionStatics } = await import('~/composables/useChampionStatics')
    vi.stubGlobal('useChampionStatics', useChampionStatics)
  })

  it('reads the patch\'s maps and a champion\'s spells once the champions are in', async () => {
    const { useStaticData } = await import('~/composables/useStaticData')
    const data = useStaticData()
    await vi.waitFor(() => expect(data.pending.value).toBe(false))

    expect(data.items.value[3157]?.name).toBe('Zhonya\'s Hourglass')
    expect(data.summoners.value[4]?.name).toBe('Flash')
    expect(data.runeTree.value?.styles).toHaveLength(1)

    expect(data.championStatic(103)).toBeNull()
    await data.loadChampion(103)
    expect(data.championStatic(103)?.championSpells.Q?.costType).toBe('Mana')
    await data.loadChampion(9)
    expect(data.championStatic(9)).toBeNull()
  })

  it('keeps what it read and tries the patch again when part of it failed', async () => {
    fetch.mockImplementation(async (url: string) => {
      if (url.endsWith('/data/en_US/summoner.json')) throw new Error('offline')
      return serve(url)
    })
    const { useStaticData } = await import('~/composables/useStaticData')
    const data = useStaticData()
    await vi.waitFor(() => expect(data.pending.value).toBe(false))

    expect(data.items.value[3157]).toBeDefined()
    expect(data.summoners.value).toEqual({})
    expect(states.get('static-patch')?.value).toBe('')
  })
})
