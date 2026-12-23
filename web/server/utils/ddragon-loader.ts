import type { ChampionStaticData } from '#shared/types/static-data'
import { ddragonDataUrl, normalizeDataDragonPatch } from '#shared/utils/ddragon'
import {
  EMPTY_CHAMPION_STATIC,
  findDataDragonChampion,
  toChampionStatic,
  type DataDragonChampionDetail,
  type DataDragonChampionEntry,
} from '#shared/utils/static-data'
import { resolveDDragonVersion } from '~~/layers/nitro/server/utils/ddragon-patch'

/**
 * A champion's name, portrait and spells on a patch. A champion DDragon does not
 * list is an absence, answered as {@link EMPTY_CHAMPION_STATIC}; an unreachable or
 * failing DDragon throws, so the hour-long cache in front of this never keeps a
 * nameless champion for a blip.
 *
 * The patch is resolved against DDragon's published versions rather than used as
 * given: a patch Riot has shipped but DDragon has not yet published answers 403
 * for the first part of every patch cycle.
 */
export async function loadStaticData(championId: number, patch: string | null): Promise<ChampionStaticData> {
  const version = await resolveDDragonVersion(normalizeDataDragonPatch(patch))

  const champions = await $fetch<{ data: Record<string, DataDragonChampionEntry> }>(ddragonDataUrl(version, 'champion.json'))
  const champion = findDataDragonChampion(champions.data, championId)
  if (!champion) return EMPTY_CHAMPION_STATIC

  const detail = await $fetch<DataDragonChampionDetail>(ddragonDataUrl(version, `champion/${champion.id}.json`))
  return toChampionStatic(detail, champion, version)
}
