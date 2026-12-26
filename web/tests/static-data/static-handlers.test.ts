import { beforeEach, describe, expect, it, vi } from 'vitest'

/**
 * The site's Data Dragon list endpoints (`/api/static/{items,summoner-spells,champions}`)
 * and its rune tree, built on the shapers the desktop app runs too: the patch
 * resolved against Data Dragon's versions, the file of that version fetched and
 * shaped. Nitro's globals are seeded before the handlers are evaluated, with the
 * caches as pass-throughs.
 */

const DD = 'https://ddragon.leagueoflegends.com/cdn'
const CD = 'https://raw.communitydragon.org'

let route: (url: string) => unknown
const fetched: string[] = []

Object.assign(globalThis, {
  $fetch: vi.fn(async (url: string) => {
    fetched.push(url)
    return route(url)
  }),
  defineCachedFunction: <A extends unknown[], R>(fn: (...args: A) => Promise<R>) => fn,
  defineEventHandler: <T>(handler: T) => handler,
  getQuery: (event: { query: Record<string, unknown> }) => event.query,
  createError: (opts: { statusCode: number, statusMessage?: string }) => Object.assign(new Error(opts.statusMessage), opts),
})
const { defineDDragonListHandler } = await import('~~/layers/nitro/server/utils/ddragon-list')
Object.assign(globalThis, { defineDDragonListHandler })

type Handler = (event: { query: Record<string, unknown> }) => Promise<unknown>
const handler = async (path: string) => (await import(path) as { default: Handler }).default
const items = await handler('~~/server/api/static/items.get')
const summonerSpells = await handler('~~/server/api/static/summoner-spells.get')
const champions = await handler('~~/layers/nitro/server/api/static/champions.get')
const runeTree = await handler('~~/server/api/static/rune-tree.get')

const dataDragon = (url: string): unknown => {
  if (url.endsWith('/api/versions.json')) return ['16.5.2', '16.4.1']
  if (url.endsWith('/item.json')) return { data: { 3157: { name: 'Zhonya\'s Hourglass', image: { full: '3157.png' }, gold: { total: 3250 }, from: ['1058'], maps: { 11: true } } } }
  if (url.endsWith('/summoner.json')) return { data: { SummonerFlash: { key: '4', name: 'Flash', image: { full: 'SummonerFlash.png' }, cooldown: [300] } } }
  if (url.endsWith('/champion.json')) return { data: { Ahri: { id: 'Ahri', key: '103', name: 'Ahri', image: { full: 'Ahri.png' } } } }
  if (url.endsWith('/v1/perks.json')) return [{ id: 8112, name: 'Electrocute', iconPath: '/lol-game-data/assets/v1/Electrocute.png' }]
  if (url.endsWith('/v1/perkstyles.json')) return { styles: [{ id: 8100, name: 'Domination', iconPath: '/lol-game-data/assets/v1/Domination.png', slots: [{ type: 'k', perks: [8112] }] }] }
  throw new Error(`404 ${url}`)
}

beforeEach(() => {
  route = dataDragon
  fetched.length = 0
})

describe('the Data Dragon list endpoints', () => {
  it('serves items with their recipe and maps, from the patch\'s newest build', async () => {
    expect(await items({ query: { patch: '16.5' } })).toEqual({
      3157: expect.objectContaining({ id: 3157, iconUrl: `${DD}/16.5.2/img/item/3157.png`, totalGold: 3250, from: [1058], maps: [11] }),
    })
    expect(fetched).toContain(`${DD}/16.5.2/data/en_US/item.json`)
  })

  it('serves summoner spells and the champion list of the latest version when no patch is asked', async () => {
    expect(await summonerSpells({ query: {} })).toEqual({ 4: expect.objectContaining({ id: 4, name: 'Flash', cooldown: 300 }) })
    expect(await champions({ query: {} })).toEqual([{ championId: 103, name: 'Ahri', iconUrl: `${DD}/16.5.2/img/champion/Ahri.png` }])
  })

  it('rejects a malformed patch before it reaches a URL', async () => {
    await expect(items({ query: { patch: '16.5/../x' } })).rejects.toMatchObject({ statusCode: 400 })
  })
})

describe('the rune tree endpoint', () => {
  it('reads the patch\'s Community Dragon directory', async () => {
    const tree = await runeTree({ query: { patch: '16.5.1' } }) as { styles: Array<{ iconUrl: string }> }
    expect(tree.styles[0]?.iconUrl).toBe(`${CD}/16.5/plugins/rcp-be-lol-game-data/global/default/v1/domination.png`)
  })

  it('falls back to latest when the patch\'s directory is not published yet', async () => {
    route = url => (url.includes('/16.6/') ? Promise.reject(new Error('404')) : dataDragon(url))
    const tree = await runeTree({ query: { patch: '16.6' } }) as { styles: Array<{ iconUrl: string }> }
    expect(tree.styles[0]?.iconUrl).toContain(`${CD}/latest/`)
  })

  it('answers a 502 when latest fails too', async () => {
    route = url => (url.startsWith(CD) ? Promise.reject(new Error('offline')) : dataDragon(url))
    await expect(runeTree({ query: { patch: '16.6' } })).rejects.toMatchObject({ statusCode: 502 })
    await expect(runeTree({ query: {} })).rejects.toMatchObject({ statusCode: 502 })
  })
})
