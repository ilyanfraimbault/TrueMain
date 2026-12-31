import type { LibraryFilters } from '~/utils/recording-games'
import { EMPTY_FILTERS, filterGames, libraryGames } from '~/utils/recording-games'

/**
 * The Recordings page's rows: what the filters leave, the one row unfolded and
 * what plays in it — the full game (`clipId` null) or one of its clips. Both
 * survive leaving the page.
 *
 * Every other page opens a row through the query: `?game=<gameId>`,
 * `?recording=<id>` (the game that just ended), `?clip=<id>`, which plays it;
 * `?layout=clips` lists every clip. A target not in the library yet waits for
 * it — the end of a game sends the player here while the library is still read.
 */
export function useGameRows() {
  const { library } = useRecordings()
  const { nameOf } = useChampionStatics()
  const route = useRoute()
  const router = useRouter()

  const filters = useState<LibraryFilters>('recordings-filters', () => ({ ...EMPTY_FILTERS }))
  const open = useState<{ key: string, clipId: string | null } | null>('recordings-open', () => null)
  /** The player asked for what is open now, so it plays; a row found open on coming back stays still. */
  const autoplay = ref(false)

  const games = computed(() => libraryGames(library.value))
  const shown = computed(() => filterGames(games.value, filters.value, nameOf))

  function toggle(key: string) {
    autoplay.value = false
    open.value = open.value?.key === key ? null : { key, clipId: null }
  }

  /** Play a clip, or the full game, in its game's row. */
  function play(key: string, clipId: string | null) {
    autoplay.value = true
    open.value = { key, clipId }
  }

  /** From "All clips", where a clip has no player: its game's row, whatever the filters. */
  function playInRow(key: string, clipId: string) {
    filters.value = { ...filters.value, layout: 'games' }
    play(key, clipId)
  }

  watch([() => route.query, games], ([query, rows]) => {
    if (query.layout === 'clips') {
      filters.value = { ...EMPTY_FILTERS, layout: 'clips' }
      void router.replace({ query: {} })
      return
    }
    const { clip, recording, game } = query
    if (!clip && !recording && !game) return
    const row = rows.find(entry => (clip && entry.clips.some(({ id }) => id === clip))
      || (recording && entry.recording?.id === recording)
      || (game && String(entry.gameId) === game))
    if (!row) return
    filters.value = { ...EMPTY_FILTERS }
    if (clip) play(row.key, String(clip))
    else if (open.value?.key !== row.key) toggle(row.key)
    void router.replace({ query: {} })
  }, { immediate: true })

  return { filters, open, autoplay, games, shown, toggle, play, playInRow }
}
