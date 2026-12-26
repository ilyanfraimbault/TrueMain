import { splitRiotId } from '#shared/utils/riot-id'

/**
 * The player the League client is signed in as, in `Account`'s two halves. The
 * client is up before it says who is signed in, so a missing Riot ID reads as
 * the login still under way; a Riot ID without a tag line keeps its name alone.
 */
export function clientIdentity(riotId: string | null | undefined): { gameName: string, tagLine: string | null } {
  if (!riotId) return { gameName: 'Logging in…', tagLine: null }
  const { gameName, tagLine } = splitRiotId(riotId)
  return { gameName, tagLine: tagLine || null }
}
