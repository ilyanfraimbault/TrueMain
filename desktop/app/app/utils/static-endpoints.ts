import type { ChampionStaticData, ChampionStaticListItem } from '#shared/types/static-data'
import { isLiveChampionId } from '#shared/utils/ddragon'
import { ddragonChampion, ddragonChampions, ddragonItems, ddragonSummoners, ddragonVersions, resolveDdragonVersion, runeTreeOf } from '~/utils/data-dragon'
import { championIconUrl } from '~/utils/static-data'

/**
 * The site's `/api/static/*` routes (`web/server/api/static`), answered in the
 * webview from Data Dragon (`data-dragon.ts`): the app has no server to run
 * them, and the shared pages ask for them by the site's paths. Each answer
 * keeps the site's shape and filtering. `undefined` means the path is not a
 * static one, and the caller sends it to TrueMain's API instead.
 */

async function championList(patch: unknown): Promise<ChampionStaticListItem[]> {
  const version = await resolveDdragonVersion(patch)
  const payload = await ddragonChampions(version)
  return Object.values(payload.data)
    .map(champion => ({
      championId: Number(champion.key),
      name: champion.name,
      iconUrl: championIconUrl(version, champion.id),
    }))
    .filter(item => isLiveChampionId(item.championId))
}

const NO_CHAMPION_STATIC: ChampionStaticData = { championName: null, championIconUrl: null, championSpells: {}, partype: '' }

/** The site's `/static/{championId}`: one champion's name, icon, Q/W/E/R and resource. */
async function championStatic(championId: number, patch: unknown): Promise<ChampionStaticData> {
  const version = await resolveDdragonVersion(patch)
  const entry = Object.values((await ddragonChampions(version)).data).find(champion => Number(champion.key) === championId)
  return entry ? await ddragonChampion(version, entry.id, entry.name) : NO_CHAMPION_STATIC
}

export async function answerStaticEndpoint(path: string, query: Record<string, unknown>): Promise<unknown> {
  switch (path) {
    case '/static/versions': return await ddragonVersions()
    case '/static/champions': return await championList(query.patch)
    case '/static/items': return await ddragonItems(await resolveDdragonVersion(query.patch))
    case '/static/summoner-spells': return await ddragonSummoners(await resolveDdragonVersion(query.patch))
    case '/static/rune-tree': return await runeTreeOf(typeof query.patch === 'string' && query.patch ? query.patch : null)
    default: {
      const championId = path.match(/^\/static\/(\d+)$/)?.[1]
      return championId ? await championStatic(Number(championId), query.patch) : undefined
    }
  }
}
