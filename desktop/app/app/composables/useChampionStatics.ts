import type { Ref } from 'vue'
import { championDisplayName } from '#shared/utils/champion-name'
import { ddragonChampions, ddragonVersions } from '~/utils/data-dragon'
import { championIconUrl, DDRAGON } from '~/utils/static-data'

export interface Champion {
  id: number
  /** Riot's alias, e.g. `MonkeyKing` — the key its art is filed under. */
  alias: string
  name: string
}

/**
 * Champion identities, straight from Data Dragon.
 *
 * The site reaches these through its Nitro proxy; the desktop app has no
 * server, so it talks to Data Dragon directly (`utils/data-dragon.ts`). Read
 * once per launch and held for the session — the set only changes on a patch,
 * and a champ select is not the moment to discover a cache miss.
 */
let inFlight: Promise<void> | null = null

/** Data Dragon ids by alias, without case — the game writes `FiddleSticks` where Data Dragon has `Fiddlesticks` — once per champion list. */
const aliasIndexes = new WeakMap<Map<number, Champion>, Map<string, number>>()

function aliasIndex(champions: Map<number, Champion>): Map<string, number> {
  let index = aliasIndexes.get(champions)
  if (!index) {
    index = new Map([...champions.values()].map(champion => [champion.alias.toLowerCase(), champion.id]))
    aliasIndexes.set(champions, index)
  }
  return index
}

export function useChampionStatics() {
  const champions = useState<Map<number, Champion>>('ddragon-champions', () => new Map())
  const patch = useState<string>('ddragon-patch', () => '')
  const loaded = useState<boolean>('ddragon-loaded', () => false)

  /** Every card on screen asks at mount; they share the one request in flight. */
  function load() {
    if (loaded.value) return Promise.resolve()
    inFlight ??= fetchChampions().finally(() => (inFlight = null))
    return inFlight
  }

  async function fetchChampions() {
    try {
      const latest = (await ddragonVersions())[0]
      if (!latest) return

      const payload = await ddragonChampions(latest)

      const next = new Map<number, Champion>()
      for (const entry of Object.values(payload.data)) {
        next.set(Number(entry.key), { id: Number(entry.key), alias: entry.id, name: entry.name })
      }
      champions.value = next
      patch.value = latest
      loaded.value = true
    }
    catch {
      // Offline, or Data Dragon is down. The draft still works on ids — the
      // panel degrades to numbers rather than failing to render.
      loaded.value = false
    }
  }

  onMounted(load)

  const aliasOf = (id: number) => champions.value.get(id)?.alias ?? null

  /** A champion's id from the alias the game or the client writes, whatever its case. */
  const idOfAlias = (alias: string): number | null => aliasIndex(champions.value).get(alias.toLowerCase()) ?? null

  const nameOf = (id: number) => championDisplayName(id, champions.value.get(id))

  const portraitOf = (id: number): string | null => {
    const champion = champions.value.get(id)
    if (!champion || !patch.value) return null
    return championIconUrl(patch.value, champion.alias)
  }

  /** A portrait from the game's alias: Data Dragon's spelling when known, the game's own otherwise. */
  const portraitOfAlias = (alias: string): string | null => {
    const id = idOfAlias(alias)
    if (id !== null) return portraitOf(id)
    return patch.value ? championIconUrl(patch.value, alias) : null
  }

  /**
   * The wide splash, for a band the text sits over. Filed by alias and not by
   * patch, so it needs the champion list but not the version.
   */
  const splashOf = (id: number): string | null => {
    const champion = champions.value.get(id)
    return champion ? splashOfAlias(champion.alias) : null
  }

  /** The tall "loading screen" art — the shape of a pick card. */
  const loadingOf = (id: number): string | null => {
    const champion = champions.value.get(id)
    return champion ? loadingOfAlias(champion.alias) : null
  }

  return {
    champions: champions as Ref<Map<number, Champion>>,
    patch,
    loaded,
    aliasOf,
    idOfAlias,
    nameOf,
    portraitOf,
    portraitOfAlias,
    splashOf,
    loadingOf,
  }
}

/** One skin's splash — skin `0` is the base art. */
export const splashOfSkin = (alias: string, skin: number) => `${DDRAGON}/img/champion/splash/${alias}_${skin}.jpg`

export const splashOfAlias = (alias: string) => splashOfSkin(alias, 0)

export const loadingOfAlias = (alias: string) => `${DDRAGON}/img/champion/loading/${alias}_0.jpg`

/**
 * The art behind the screens that have no champion of their own — waiting for
 * the client, the lobby. A short list of splashes that read well dimmed and
 * cropped, rotated by the day so the app does not open on the same picture
 * forever. Nothing else is derived from it.
 */
const BACKDROPS = ['Ahri', 'Aatrox', 'Kaisa', 'Yone', 'Leona', 'Jinx', 'Sylas', 'Senna']

export function backdropAlias(): string {
  const day = Math.floor(Date.now() / 86_400_000)
  return BACKDROPS[day % BACKDROPS.length] ?? 'Ahri'
}
