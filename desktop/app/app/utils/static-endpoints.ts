import type { ChampionStaticData } from '#shared/types/static-data'
import { communityDragonPatch, EMPTY_CHAMPION_STATIC, toChampionStaticList } from '#shared/utils/static-data'
import { ddragonChampions, ddragonChampionStatic, ddragonItems, ddragonSummoners, ddragonVersions, resolveDdragonVersion, runeTreeOf } from '~/utils/data-dragon'

/**
 * The site's `/api/static/*` routes (`web/server/api/static`), answered in the
 * webview from Data Dragon (`data-dragon.ts`) with the site's own shapers: the
 * app has no server to run them, and the shared pages ask for them by the site's
 * paths. `undefined` means the path is not a static one, and the caller sends it
 * to TrueMain's API instead.
 */

/** The site's `/static/{championId}`: one champion's name, icon, Q/W/E/R and resource. */
async function championStatic(championId: number, patch: unknown): Promise<ChampionStaticData> {
  return (await ddragonChampionStatic(await resolveDdragonVersion(patch), championId)) ?? EMPTY_CHAMPION_STATIC
}

export async function answerStaticEndpoint(path: string, query: Record<string, unknown>): Promise<unknown> {
  switch (path) {
    case '/static/versions': return await ddragonVersions()
    case '/static/champions': {
      const version = await resolveDdragonVersion(query.patch)
      return toChampionStaticList((await ddragonChampions(version)).data, version)
    }
    case '/static/items': return await ddragonItems(await resolveDdragonVersion(query.patch))
    case '/static/summoner-spells': return await ddragonSummoners(await resolveDdragonVersion(query.patch))
    case '/static/rune-tree': return await runeTreeOf(communityDragonPatch(query.patch))
    default: {
      const championId = path.match(/^\/static\/(\d+)$/)?.[1]
      return championId ? await championStatic(Number(championId), query.patch) : undefined
    }
  }
}
