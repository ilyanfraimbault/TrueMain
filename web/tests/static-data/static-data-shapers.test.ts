import { describe, expect, it } from 'vitest'
import {
  canAppearOnTheRift,
  communityDragonPatch,
  communityDragonPrefix,
  findDataDragonChampion,
  pickDataDragonVersion,
  toChampionStatic,
  toChampionStaticList,
  toRuneTree,
  toStaticItems,
  toStaticSummonerSpells,
} from '#shared/utils/static-data'

/**
 * The Data Dragon and Community Dragon shapers the site's static endpoints and the
 * desktop app's webview loader both run, so one patch reads the same in each.
 */

const DD = 'https://ddragon.leagueoflegends.com/cdn'
const CD = 'https://raw.communitydragon.org'
const CD_SUFFIX = 'plugins/rcp-be-lol-game-data/global/default'

const ahri = { id: 'Ahri', key: '103', name: 'Ahri', image: { full: 'Ahri.png' } }
const wukong = { id: 'MonkeyKing', key: '62', name: 'Wukong', image: { full: 'MonkeyKing.png' } }
const jadeAhri = { id: 'Jade_Ahri', key: '60103', name: 'Ahri', image: { full: 'Jade_Ahri.png' } }

describe('pickDataDragonVersion', () => {
  const versions = ['16.5.2', '16.5.1', '16.4.1']

  it('reads the newest build of the patch\'s major.minor', () => {
    expect(pickDataDragonVersion(versions, '16.5.1')).toBe('16.5.2')
    expect(pickDataDragonVersion(versions, '16.4.1')).toBe('16.4.1')
  })

  it('falls back to the newest version for no patch or one not published yet', () => {
    expect(pickDataDragonVersion(versions, null)).toBe('16.5.2')
    expect(pickDataDragonVersion(versions, '16.6.1')).toBe('16.5.2')
  })

  it('has nothing to pick from an empty list', () => {
    expect(pickDataDragonVersion([], '16.5.1')).toBeUndefined()
  })
})

describe('canAppearOnTheRift', () => {
  const item = (maps?: Record<string, boolean>) => ({ name: 'x', image: { full: 'x.png' }, maps })

  it('keeps an item sold on the Rift, whatever else it is sold on', () => {
    expect(canAppearOnTheRift(item({ 11: true, 12: true, 30: false }))).toBe(true)
  })

  it('keeps a granted item sold on no map', () => {
    expect(canAppearOnTheRift(item({ 11: false, 12: false }))).toBe(true)
    expect(canAppearOnTheRift(item())).toBe(true)
  })

  it('drops a variant sold only in other modes', () => {
    expect(canAppearOnTheRift(item({ 11: false, 12: true }))).toBe(false)
    expect(canAppearOnTheRift(item({ 30: true }))).toBe(false)
  })
})

describe('toStaticItems', () => {
  it('keys items by id with their icon, gold, shop flags, recipe and maps', () => {
    const items = toStaticItems({
      3157: {
        name: 'Zhonya\'s Hourglass',
        image: { full: '3157.png' },
        gold: { total: 3250, purchasable: true },
        plaintext: 'Stasis',
        description: '<mainText>…</mainText>',
        tags: ['Armor'],
        from: ['1058', '3108'],
        maps: { 11: true, 12: false, 30: true },
      },
      3599: { name: 'Black Spear', image: { full: '3599.png' }, gold: { purchasable: false }, inStore: false },
    }, '16.5.1')

    expect(items[3157]).toEqual({
      id: 3157,
      name: 'Zhonya\'s Hourglass',
      iconUrl: `${DD}/16.5.1/img/item/3157.png`,
      totalGold: 3250,
      purchasable: true,
      inStore: undefined,
      plaintext: 'Stasis',
      description: '<mainText>…</mainText>',
      tags: ['Armor'],
      from: [1058, 3108],
      maps: [11, 30],
    })
    expect(items[3599]).toMatchObject({ totalGold: 0, purchasable: false, inStore: false, from: undefined, maps: undefined })
  })
})

describe('toStaticSummonerSpells', () => {
  it('keys spells by their numeric key with the first cooldown', () => {
    const spells = toStaticSummonerSpells({
      SummonerFlash: { key: '4', name: 'Flash', image: { full: 'SummonerFlash.png' }, description: 'Blink', cooldown: [300], summonerLevel: 7 },
    }, '16.5.1')

    expect(spells[4]).toEqual({
      id: 4,
      name: 'Flash',
      iconUrl: `${DD}/16.5.1/img/spell/SummonerFlash.png`,
      description: 'Blink',
      cooldown: 300,
      summonerLevel: 7,
    })
  })
})

describe('the champion shapers', () => {
  const list = { Ahri: ahri, MonkeyKing: wukong, Jade_Ahri: jadeAhri }

  it('lists live champions with their icon, alternate-mode kits left out', () => {
    expect(toChampionStaticList(list, '16.5.1')).toEqual([
      { championId: 103, name: 'Ahri', iconUrl: `${DD}/16.5.1/img/champion/Ahri.png` },
      { championId: 62, name: 'Wukong', iconUrl: `${DD}/16.5.1/img/champion/MonkeyKing.png` },
    ])
  })

  it('finds a champion by its numeric id', () => {
    expect(findDataDragonChampion(list, 62)).toBe(wukong)
    expect(findDataDragonChampion(list, 999)).toBeUndefined()
  })

  it('shapes Q/W/E/R and resolves the resource placeholder in a cost', () => {
    const spell = (slot: string, costType?: string) => ({ name: `Ahri ${slot}`, image: { full: `Ahri${slot}.png` }, costType, cooldownBurn: '8', costBurn: '55', rangeBurn: '900' })
    const detail = {
      data: { Ahri: { partype: 'Mana', spells: [spell('Q', ' {{ abilityresourcename }}'), spell('W', '((abilityresourcename))'), spell('E', 'No Cost'), spell('R'), spell('X')] } },
    }

    const shaped = toChampionStatic(detail, ahri, '16.5.1')

    expect(shaped).toMatchObject({ championName: 'Ahri', championIconUrl: `${DD}/16.5.1/img/champion/Ahri.png`, partype: 'Mana' })
    expect(Object.keys(shaped.championSpells)).toEqual(['Q', 'W', 'E', 'R'])
    expect(shaped.championSpells.Q).toEqual({
      key: 'Q',
      name: 'Ahri Q',
      iconUrl: `${DD}/16.5.1/img/spell/AhriQ.png`,
      description: undefined,
      cooldownBurn: '8',
      costBurn: '55',
      costType: ' Mana',
      rangeBurn: '900',
    })
    expect(shaped.championSpells.W?.costType).toBe('Mana')
    expect(shaped.championSpells.E?.costType).toBe('No Cost')
    expect(shaped.championSpells.R?.costType).toBeUndefined()
  })

  it('reads no resource when the champion has none, and no spells when the detail lacks them', () => {
    const shaped = toChampionStatic({ data: { Ahri: { spells: [{ name: 'Q', image: { full: 'Q.png' }, costType: ' {{ abilityresourcename }}' }] } } }, ahri, '16.5.1')
    expect(shaped.partype).toBe('')
    expect(shaped.championSpells.Q?.costType).toBeUndefined()

    expect(toChampionStatic({ data: {} }, ahri, '16.5.1').championSpells).toEqual({})
  })
})

describe('Community Dragon', () => {
  it('names a patch by its major.minor directory, and anything else latest', () => {
    expect(communityDragonPatch('15.10.1')).toBe('15.10')
    expect(communityDragonPatch('15.10')).toBe('15.10')
    expect(communityDragonPatch('')).toBeNull()
    expect(communityDragonPatch('15')).toBeNull()
    expect(communityDragonPatch('../15.10')).toBeNull()
    expect(communityDragonPatch(['15.10'])).toBeNull()
    expect(communityDragonPrefix('15.10.1')).toBe(`${CD}/15.10/${CD_SUFFIX}`)
    expect(communityDragonPrefix(null)).toBe(`${CD}/latest/${CD_SUFFIX}`)
  })

  it('shapes the rune tree, icons on the patch\'s directory', () => {
    const shard = (id: number) => ({ type: 'kStatMod', perks: [id, id + 1, id + 2] })
    const tree = toRuneTree(
      [
        { id: 8112, name: 'Electrocute', iconPath: '/lol-game-data/assets/v1/perk-images/Electrocute.png', shortDesc: 'Burst', longDesc: 'Hit thrice' },
        { id: 8126, name: 'Cheap Shot', iconPath: '' },
      ],
      [
        {
          id: 8100,
          name: 'Domination',
          iconPath: '/lol-game-data/assets/v1/Domination.png',
          tooltip: 'Hunt and eliminate ',
          slots: [{ type: 'kKeyStone', perks: [8112] }, { type: 'kMixedRegularSplashable', perks: [8126] }, { type: 'k', perks: [] }, { type: 'k', perks: [] }, shard(5005), shard(5008), shard(5001)],
        },
        { id: 8000, name: 'Precision', iconPath: '/lol-game-data/assets/v1/Precision.png', slots: [] },
      ],
      '16.5',
    )

    expect(tree.perks[8112]).toEqual({
      id: 8112,
      name: 'Electrocute',
      iconUrl: `${CD}/16.5/${CD_SUFFIX}/v1/perk-images/electrocute.png`,
      shortDesc: 'Burst',
      longDesc: 'Hit thrice',
    })
    expect(tree.perks[8126]?.iconUrl).toBe('')
    expect(tree.perkStyles[8100]).toEqual({ id: 8100, name: 'Domination', iconUrl: `${CD}/16.5/${CD_SUFFIX}/v1/domination.png`, tooltip: 'Hunt and eliminate' })
    expect(tree.perkStyles[8000]?.tooltip).toBeUndefined()
    expect(tree.styles[0]).toEqual({ styleId: 8100, name: 'Domination', iconUrl: `${CD}/16.5/${CD_SUFFIX}/v1/domination.png`, keystones: [8112], subRows: [[8126], [], []] })
    expect(tree.styles[1]).toMatchObject({ keystones: [], subRows: [] })
    expect(tree.shardSlots).toEqual([[5005, 5006, 5007], [5008, 5009, 5010], [5001, 5002, 5003]])
  })

  it('reads no shards from an empty style list', () => {
    expect(toRuneTree([], [], null)).toEqual({ styles: [], perks: {}, perkStyles: {}, shardSlots: [] })
  })
})
