import type { RuneTreeResponse } from '#shared/types/static-data'
import {
  communityDragonPatch,
  communityDragonPrefix,
  toRuneTree,
  type CommunityDragonPerk,
  type CommunityDragonPerkStyle,
} from '#shared/utils/static-data'

async function fetchRuneTree(patch: string | null): Promise<RuneTreeResponse> {
  const prefix = communityDragonPrefix(patch)
  const [perks, perkStyles] = await Promise.all([
    $fetch<CommunityDragonPerk[]>(`${prefix}/v1/perks.json`),
    $fetch<{ styles: CommunityDragonPerkStyle[] }>(`${prefix}/v1/perkstyles.json`),
  ])
  return toRuneTree(perks, perkStyles.styles, patch)
}

const loadRuneTree = defineCachedFunction(
  async (_event, patch: string | null): Promise<RuneTreeResponse> => {
    // CommunityDragon publishes the per-patch directory hours-to-days after
    // DDragon lists the version in versions.json, so early in a patch cycle
    // the pinned URL 404s while `latest` already serves the new data. Fall
    // back to `latest` (icon URLs included) rather than 502ing — a 502 here
    // starves `staticBundleReady` on every profile page. The fallback payload
    // does get cached under the patch key for 1h, which is fine: rune data
    // barely changes between patches and the next miss retries the pinned URL.
    try {
      return await fetchRuneTree(patch)
    }
    catch (patchError) {
      // On errors with `latest` itself, bubble up as 502 — we'd rather fail
      // once and let the next request retry than cache an empty
      // `RuneTreeResponse` for 1h on a transient outage. Same trade-off as
      // `loadDDragonVersions`.
      if (patch === null) {
        throw createError({
          statusCode: 502,
          statusMessage: 'CommunityDragon rune tree fetch failed',
          cause: patchError,
        })
      }
      return fetchRuneTree(null).catch((error) => {
        throw createError({
          statusCode: 502,
          statusMessage: 'CommunityDragon rune tree fetch failed',
          cause: error,
        })
      })
    }
  },
  {
    maxAge: 60 * 60,
    name: 'cdragon-rune-tree',
    // Cache key includes the patch so two pages on different patches don't
    // step on each other's cached payload.
    getKey: (_event, patch: string | null) => `rune-tree:${patch ?? 'latest'}`,
  },
)

export default defineEventHandler(async (event): Promise<RuneTreeResponse> => {
  const { patch } = getQuery(event)
  return loadRuneTree(event, communityDragonPatch(patch))
})
