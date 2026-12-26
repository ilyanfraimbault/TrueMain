import type {
  ChampionStaticData,
  ChampionStaticListItem,
  RuneTreeResponse,
  RuneTreeStyle,
  StaticChampionSpellData,
  StaticItemData,
  StaticPerkData,
  StaticPerkStyleData,
  StaticSummonerSpellData,
} from '../types/static-data'
import { ddragonImageUrl, getChampionSpellImageUrl, getSummonerSpellImageUrl, isLiveChampionId } from './ddragon'

/**
 * Data Dragon and Community Dragon files, shaped into the static payloads the
 * apps read (`../types/static-data`). Pure: raw JSON in, payload out. Each host
 * keeps its own fetching, caching and errors around them — the site's Nitro
 * handlers (`server/api/static`, `layers/nitro`), and the desktop app, which has
 * no server and fetches the same files from its webview (`utils/data-dragon.ts`)
 * — so one patch reads the same everywhere.
 */

export interface DataDragonItem {
  name: string
  image: { full: string }
  gold?: { total?: number, purchasable?: boolean }
  inStore?: boolean
  plaintext?: string
  description?: string
  tags?: string[]
  from?: string[]
  maps?: Record<string, boolean>
}

export interface DataDragonSummonerSpell {
  key: string
  name: string
  image: { full: string }
  description?: string
  cooldown?: number[]
  summonerLevel?: number
}

/** One entry of `champion.json`; `id` is the alias its files are named after (`MonkeyKing`). */
export interface DataDragonChampionEntry {
  id: string
  key: string
  name: string
  image: { full: string }
}

/** `champion/<alias>.json`. */
export interface DataDragonChampionDetail {
  data: Record<string, {
    partype?: string
    spells: Array<{
      name: string
      image: { full: string }
      description?: string
      cooldownBurn?: string
      costBurn?: string
      costType?: string
      rangeBurn?: string
    }>
  }>
}

export interface CommunityDragonPerk {
  id: number
  name: string
  iconPath: string
  shortDesc?: string
  longDesc?: string
}

export interface CommunityDragonPerkStyle {
  id: number
  name: string
  iconPath: string
  tooltip?: string
  slots: Array<{ type: string, perks: number[] }>
}

/**
 * The published version a normalized patch (`16.5.1`, see
 * `normalizeDataDragonPatch`) is read from: the newest build of its
 * `major.minor`, or the newest version overall when Data Dragon has none yet or
 * no patch was asked. Riot ships a patch before Data Dragon publishes it, and an
 * unpublished version's CDN path answers 403, so the previous patch's assets are
 * the better answer. `undefined` only for an empty list.
 */
export function pickDataDragonVersion(versions: readonly string[], normalizedPatch: string | null): string | undefined {
  if (!normalizedPatch) return versions[0]
  const [major, minor] = normalizedPatch.split('.')
  return versions.find(version => version.startsWith(`${major}.${minor}.`)) ?? versions[0]
}

/**
 * Whether an item can turn up in a Summoner's Rift game: sold there, or sold on no
 * map at all — the jungle companions' upgrades and the lane-quest rewards are
 * granted, not bought, and still land in builds. The ARAM, Arena and other-mode
 * variants are the rest.
 */
export function canAppearOnTheRift(item: DataDragonItem): boolean {
  const soldOn = Object.entries(item.maps ?? {}).filter(([, sold]) => sold).map(([map]) => map)
  return soldOn.length === 0 || soldOn.includes(SUMMONERS_RIFT_MAP)
}

const SUMMONERS_RIFT_MAP = '11'

/** `item.json`'s `data`, by item id. */
export function toStaticItems(data: Record<string, DataDragonItem>, version: string): Record<number, StaticItemData> {
  return Object.fromEntries(
    Object.entries(data).map(([id, item]) => [
      Number(id),
      {
        id: Number(id),
        name: item.name,
        iconUrl: ddragonImageUrl(version, 'item', item.image.full),
        totalGold: item.gold?.total ?? 0,
        purchasable: item.gold?.purchasable,
        inStore: item.inStore,
        plaintext: item.plaintext,
        description: item.description,
        tags: item.tags,
        from: item.from?.map(Number),
        maps: item.maps ? Object.entries(item.maps).filter(([, sold]) => sold).map(([map]) => Number(map)) : undefined,
      } satisfies StaticItemData,
    ]),
  )
}

/** `summoner.json`'s `data`, by spell id. */
export function toStaticSummonerSpells(data: Record<string, DataDragonSummonerSpell>, version: string): Record<number, StaticSummonerSpellData> {
  return Object.fromEntries(
    Object.values(data).map(spell => [
      Number(spell.key),
      {
        id: Number(spell.key),
        name: spell.name,
        iconUrl: getSummonerSpellImageUrl(spell.image.full, version) ?? '',
        description: spell.description,
        cooldown: spell.cooldown?.[0],
        summonerLevel: spell.summonerLevel,
      } satisfies StaticSummonerSpellData,
    ]),
  )
}

/** `champion.json`'s `data` as the champion list, alternate-mode kits left out (`isLiveChampionId`). */
export function toChampionStaticList(data: Record<string, DataDragonChampionEntry>, version: string): ChampionStaticListItem[] {
  return Object.values(data)
    .map(champion => ({
      championId: Number(champion.key),
      name: champion.name,
      iconUrl: ddragonImageUrl(version, 'champion', champion.image.full),
    }))
    .filter(item => isLiveChampionId(item.championId))
}

/** A champion's `champion.json` entry by its numeric id (Data Dragon's `key`). */
export function findDataDragonChampion(data: Record<string, DataDragonChampionEntry>, championId: number): DataDragonChampionEntry | undefined {
  return Object.values(data).find(champion => Number(champion.key) === championId)
}

/** The answer for a champion Data Dragon does not list. */
export const EMPTY_CHAMPION_STATIC: ChampionStaticData = {
  championName: null,
  championIconUrl: null,
  championSpells: {},
  partype: '',
}

/**
 * Data Dragon ships some `costType` values as the literal placeholder
 * `" {{ abilityresourcename }}"` (or `(( … ))`): the champion's `partype` (Mana,
 * Energy, …) stands in for it. With no `partype` only whitespace is left, which
 * reads as no resource rather than "Cost: 50 ".
 */
function resolveCostType(costType: string | undefined, partype: string): string | undefined {
  if (!costType) return costType
  const resolved = costType
    .replace(/\{\{\s*abilityresourcename\s*\}\}/gi, partype)
    .replace(/\(\(\s*abilityresourcename\s*\)\)/gi, partype)
  return resolved.trim() === '' ? undefined : resolved
}

const SPELL_SLOTS = ['Q', 'W', 'E', 'R'] as const

/** One champion's name, portrait, Q/W/E/R and resource, from its list entry and `champion/<alias>.json`. */
export function toChampionStatic(detail: DataDragonChampionDetail, champion: DataDragonChampionEntry, version: string): ChampionStaticData {
  const partype = detail.data[champion.id]?.partype ?? ''
  const championSpells: Record<string, StaticChampionSpellData> = Object.fromEntries(
    (detail.data[champion.id]?.spells ?? []).slice(0, SPELL_SLOTS.length).flatMap((spell, index) => {
      const key = SPELL_SLOTS[index]
      if (!key) return []
      return [[key, {
        key,
        name: spell.name,
        iconUrl: getChampionSpellImageUrl(spell.image.full, version) ?? '',
        description: spell.description,
        cooldownBurn: spell.cooldownBurn,
        costBurn: spell.costBurn,
        costType: resolveCostType(spell.costType, partype),
        rangeBurn: spell.rangeBurn,
      }]]
    }),
  )
  return {
    championName: champion.name,
    championIconUrl: ddragonImageUrl(version, 'champion', champion.image.full),
    championSpells,
    partype,
  }
}

const COMMUNITY_DRAGON_BASE = 'https://raw.communitydragon.org'
const COMMUNITY_DRAGON_PATH_SUFFIX = 'plugins/rcp-be-lol-game-data/global/default'
// Strictly `major.minor` or `major.minor.patch`, so a caller-supplied patch
// cannot traverse out of the Community Dragon prefix.
const COMMUNITY_DRAGON_PATCH_RE = /^\d+\.\d+(?:\.\d+)?$/

/**
 * A caller's patch as Community Dragon names its directories (`15.10.1` →
 * `15.10`); `null`, its `latest`, for no patch or anything malformed.
 */
export function communityDragonPatch(patch: unknown): string | null {
  if (typeof patch !== 'string' || !COMMUNITY_DRAGON_PATCH_RE.test(patch)) return null
  const [major, minor] = patch.split('.')
  return `${major}.${minor}`
}

/**
 * Community Dragon's game-data root for a patch. A patch directory answers with a
 * year-long `cache-control`, `latest` with a short one, so pinning it lets the
 * browser and IPX keep the bytes without going stale on a new patch.
 */
export function communityDragonPrefix(patch: string | null): string {
  return `${COMMUNITY_DRAGON_BASE}/${communityDragonPatch(patch) ?? 'latest'}/${COMMUNITY_DRAGON_PATH_SUFFIX}`
}

function rewriteCdragonAsset(iconPath: string, patch: string | null): string {
  if (!iconPath) return ''
  return iconPath.toLowerCase().replace(/^\/lol-game-data\/assets/, communityDragonPrefix(patch))
}

/** `v1/perks.json` and `v1/perkstyles.json`'s `styles` as the rune tree, icons on `patch`'s directory. */
export function toRuneTree(perks: CommunityDragonPerk[], perkStyles: CommunityDragonPerkStyle[], patch: string | null): RuneTreeResponse {
  const perkMap: Record<number, StaticPerkData> = Object.fromEntries(perks.map(perk => [perk.id, {
    id: perk.id,
    name: perk.name,
    iconUrl: rewriteCdragonAsset(perk.iconPath, patch),
    shortDesc: perk.shortDesc,
    longDesc: perk.longDesc,
  }]))
  const perkStyleMap: Record<number, StaticPerkStyleData> = Object.fromEntries(perkStyles.map(style => [style.id, {
    id: style.id,
    name: style.name,
    iconUrl: rewriteCdragonAsset(style.iconPath, patch),
    // Community Dragon pads some summaries with a trailing space.
    tooltip: style.tooltip?.trim() || undefined,
  }]))

  // Seven slots per style: 0 the keystones, 1-3 the regular rows, 4-6 the stat
  // shards, the same for every style and so read once.
  const styles: RuneTreeStyle[] = perkStyles.map(style => ({
    styleId: style.id,
    name: style.name,
    iconUrl: rewriteCdragonAsset(style.iconPath, patch),
    keystones: style.slots[0]?.perks ?? [],
    subRows: style.slots.slice(1, 4).map(slot => slot.perks),
  }))
  const first = perkStyles[0]
  const shardSlots = first ? first.slots.slice(4, 7).map(slot => slot.perks) : []

  return { styles, perks: perkMap, perkStyles: perkStyleMap, shardSlots }
}
