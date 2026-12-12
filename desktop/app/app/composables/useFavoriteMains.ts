import type { ProfileReadModel } from '#shared/contract/api'
import type { FavoriteTruemain } from '#common/utils/favorites'
import { useKeyedRead } from '~/composables/useKeyedRead'

/** A favorite's profile: `undefined` while unasked, `null` when it could not be read. */
type Profile = ProfileReadModel | null

/**
 * The true mains the player follows (the site's favorites, #531) who main a
 * champion — what the build view lists first (#1733), since the reason to
 * follow a main is to copy what they run. Whether a favorite mains the
 * champion is read from their profile's mains, asked once per launch for each
 * favorite; one whose profile cannot be read is left out rather than guessed.
 */
export function useFavoriteMains(championId: MaybeRefOrGetter<number>) {
  const { favorites } = useFavoriteTruemains()
  const profiles = useKeyedRead<Profile>('favorite-profiles')

  // Not tracked any more, or TrueMain unreachable: the list goes without them.
  const ask = (nameTag: string) => profiles.load(nameTag, () =>
    apiGet<ProfileReadModel>(`/truemains/${encodeURIComponent(nameTag)}/profile`).catch(() => null))

  watch(favorites, (list) => {
    for (const favorite of list) void ask(favorite.nameTag)
  }, { immediate: true })

  return computed<{ favorite: FavoriteTruemain, profile: ProfileReadModel }[]>(() => {
    const id = toValue(championId)
    return favorites.value.flatMap((favorite) => {
      const profile = profiles.answerOf(favorite.nameTag)
      return profile?.mains.some(main => main.championId === id) ? [{ favorite, profile }] : []
    })
  })
}
