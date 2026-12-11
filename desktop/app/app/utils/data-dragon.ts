import type { ChampionStaticData, RuneTreeResponse, StaticItemData, StaticSummonerSpellData } from '#shared/types/static-data'
import type { ChampionDetailResponse, ItemListResponse, SummonerListResponse } from '~/utils/static-data'
import { DDRAGON, fetchRuneTree, toChampionStatic, toItemsMap, toSummonersMap } from '~/utils/static-data'

/**
 * The app's one way to Data Dragon (and Community Dragon's rune tree): every
 * file fetched once per launch and version, shaped once, and shared by the
 * statics composables and the shared pages' `/static/*` answers
 * (`static-endpoints.ts`). One locale, the site's (`en_US`). A failed fetch is
 * forgotten, so the next ask tries again.
 */
const DDRAGON_VERSIONS = 'https://ddragon.leagueoflegends.com/api/versions.json'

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

/** `16.19` → the newest `16.19.x` Data Dragon publishes; nothing asked, or nothing matching → the latest. */
export async function resolveDdragonVersion(patch: unknown): Promise<string> {
  const list = await ddragonVersions()
  const asked = typeof patch === 'string' ? patch : ''
  return list.find(version => asked && (version === asked || version.startsWith(`${asked}.`))) ?? list[0]!
}

export interface ChampionListResponse {
  data: Record<string, { id: string, key: string, name: string, image: { full: string } }>
}

export const ddragonChampions = (version: string) =>
  once(`champions:${version}`, () => $fetch<ChampionListResponse>(`${DDRAGON}/${version}/data/en_US/champion.json`))

export const ddragonItems = (version: string): Promise<Record<number, StaticItemData>> =>
  once(`items:${version}`, async () => toItemsMap(await $fetch<ItemListResponse>(`${DDRAGON}/${version}/data/en_US/item.json`), version))

export const ddragonSummoners = (version: string): Promise<Record<number, StaticSummonerSpellData>> =>
  once(`summoners:${version}`, async () => toSummonersMap(await $fetch<SummonerListResponse>(`${DDRAGON}/${version}/data/en_US/summoner.json`), version))

/** A patch's rune tree; `null` is Community Dragon's latest. */
export const runeTreeOf = (patch: string | null): Promise<RuneTreeResponse> =>
  once(`runes:${patch ?? ''}`, () => fetchRuneTree(patch))

/** One champion's Q/W/E/R and resource, by its Data Dragon alias. */
export const ddragonChampion = (version: string, alias: string, name: string): Promise<ChampionStaticData> =>
  once(`champion:${version}:${alias}`, async () =>
    toChampionStatic(await $fetch<ChampionDetailResponse>(`${DDRAGON}/${version}/data/en_US/champion/${alias}.json`), alias, name, version))
