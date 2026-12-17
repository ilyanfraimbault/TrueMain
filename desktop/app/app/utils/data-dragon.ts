import type { ChampionStaticData, RuneTreeResponse, StaticItemData, StaticSummonerSpellData } from '#shared/types/static-data'
import { ddragonDataUrl, ddragonImageUrl, normalizeDataDragonPatch, PATCH_PATTERN } from '#shared/utils/ddragon'
import {
  communityDragonPrefix,
  findDataDragonChampion,
  pickDataDragonVersion,
  toChampionStatic,
  toRuneTree,
  toStaticItems,
  toStaticSummonerSpells,
  type CommunityDragonPerk,
  type CommunityDragonPerkStyle,
  type DataDragonChampionDetail,
  type DataDragonChampionEntry,
  type DataDragonItem,
  type DataDragonSummonerSpell,
} from '#shared/utils/static-data'

/**
 * The app's one way to Data Dragon (and Community Dragon's rune tree): every
 * file fetched once per launch and version, shaped once by the site's own
 * shapers (`#shared/utils/static-data`), and shared by the statics composables
 * and the shared pages' `/static/*` answers (`static-endpoints.ts`). One
 * locale, the site's (`en_US`). A failed fetch is forgotten, so the next ask
 * tries again.
 */
export const DDRAGON = 'https://ddragon.leagueoflegends.com/cdn'
const DDRAGON_VERSIONS = 'https://ddragon.leagueoflegends.com/api/versions.json'

/** A champion's square icon, by its Data Dragon alias. */
export const championIconUrl = (version: string, alias: string) => ddragonImageUrl(version, 'champion', `${alias}.png`)

const loads = new Map<string, Promise<unknown>>()

function once<T>(key: string, load: () => Promise<T>): Promise<T> {
  let pending = loads.get(key) as Promise<T> | undefined
  if (!pending) {
    pending = load().catch((error: unknown) => {
      loads.delete(key)
      throw error
    })
    loads.set(key, pending)
  }
  return pending
}

/** Data Dragon's version list, newest first. */
export const ddragonVersions = () => once('versions', () => $fetch<string[]>(DDRAGON_VERSIONS))

/**
 * The version a patch is read from, picked as the site picks it: `16.19` or
 * `16.19.1` → the newest `16.19.x`; nothing asked, a malformed patch or none
 * matching → the latest. Where the site answers a malformed patch with a 400,
 * the app has no caller to tell and reads the latest.
 */
export async function resolveDdragonVersion(patch: unknown): Promise<string> {
  const normalized = typeof patch === 'string' ? normalizeDataDragonPatch(patch) : null
  const version = pickDataDragonVersion(await ddragonVersions(), normalized && PATCH_PATTERN.test(normalized) ? normalized : null)
  if (!version) throw new Error('Data Dragon lists no versions')
  return version
}

export interface ChampionListResponse {
  data: Record<string, DataDragonChampionEntry>
}

export const ddragonChampions = (version: string) =>
  once(`champions:${version}`, () => $fetch<ChampionListResponse>(ddragonDataUrl(version, 'champion.json')))

export const ddragonItems = (version: string): Promise<Record<number, StaticItemData>> =>
  once(`items:${version}`, async () =>
    toStaticItems((await $fetch<{ data: Record<string, DataDragonItem> }>(ddragonDataUrl(version, 'item.json'))).data, version))

export const ddragonSummoners = (version: string): Promise<Record<number, StaticSummonerSpellData>> =>
  once(`summoners:${version}`, async () =>
    toStaticSummonerSpells((await $fetch<{ data: Record<string, DataDragonSummonerSpell> }>(ddragonDataUrl(version, 'summoner.json'))).data, version))

async function fetchRuneTree(patch: string | null): Promise<RuneTreeResponse> {
  const prefix = communityDragonPrefix(patch)
  const [perks, perkStyles] = await Promise.all([
    $fetch<CommunityDragonPerk[]>(`${prefix}/v1/perks.json`),
    $fetch<{ styles: CommunityDragonPerkStyle[] }>(`${prefix}/v1/perkstyles.json`),
  ])
  return toRuneTree(perks, perkStyles.styles, patch)
}

/**
 * A patch's rune tree, by Community Dragon's `major.minor` (`communityDragonPatch`);
 * `null` is its latest. Community Dragon publishes a patch's directory after Data
 * Dragon lists the version, so a pinned patch that fails falls back to `latest`, as
 * the site does.
 */
export const runeTreeOf = (patch: string | null): Promise<RuneTreeResponse> =>
  once(`runes:${patch ?? ''}`, () => fetchRuneTree(patch).catch((error: unknown) => {
    if (patch === null) throw error
    return fetchRuneTree(null)
  }))

/** One champion's Q/W/E/R and resource on a version; `null` for a champion Data Dragon does not list. */
export async function ddragonChampionStatic(version: string, championId: number): Promise<ChampionStaticData | null> {
  const champion = findDataDragonChampion((await ddragonChampions(version)).data, championId)
  if (!champion) return null
  return once(`champion:${version}:${champion.id}`, async () =>
    toChampionStatic(await $fetch<DataDragonChampionDetail>(ddragonDataUrl(version, `champion/${champion.id}.json`)), champion, version))
}
