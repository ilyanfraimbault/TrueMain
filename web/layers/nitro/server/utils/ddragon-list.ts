import { ddragonDataUrl } from '../../../../shared/utils/ddragon'
import { normalizeRequestedPatch, resolveDDragonVersion } from './ddragon-patch'

/**
 * An `/api/static/*` endpoint serving one Data Dragon list file (`champion.json`,
 * `item.json`, `summoner.json`), mapped by `map` to the shape the apps read and
 * cached for an hour under `name`.
 *
 * Cached on the resolved patch — not on the raw query param. Without this,
 * "?patch=" (the no-patch case) would cache against a fixed key and keep serving
 * the previous patch's data after a new patch ships on DDragon.
 */
export function defineDDragonListHandler<Entry, Result>(
  file: string,
  name: string,
  map: (data: Record<string, Entry>, version: string) => Result,
) {
  const loadForVersion = defineCachedFunction(
    async (version: string): Promise<Result> => {
      const list = await $fetch<{ data: Record<string, Entry> }>(ddragonDataUrl(version, file))
      return map(list.data, version)
    },
    {
      maxAge: 60 * 60,
      name,
      getKey: (version: string) => version,
    },
  )

  return defineEventHandler(async (event): Promise<Result> => {
    const { patch } = getQuery(event) as { patch?: string }
    // Backend scopes expose patches in the short "16.5" form; DDragon CDN paths
    // need "16.5.1". Normalize (and validate) here so a caller can pass the patch
    // straight from a champion summary, then resolve it against the versions
    // DDragon actually publishes — none supplied means the latest, and a patch
    // Riot has shipped but DDragon has not falls back rather than 403ing (#1693).
    return loadForVersion(await resolveDDragonVersion(normalizeRequestedPatch(patch)))
  })
}
