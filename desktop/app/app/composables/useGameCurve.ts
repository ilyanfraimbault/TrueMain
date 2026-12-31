import type { Ref } from 'vue'
import type { RecordingWinProbability } from '~/types/recordings'
import type { LibraryGame } from '~/utils/recording-games'
import { finalKey } from '~/utils/recording-games'
import { momentCast } from '#common/utils/recording-moments'
import { recapWinProbability } from '~/utils/recording-win-probability'

/**
 * What a recorded game's timeline draws besides its moments: the win-probability
 * curve on the full video, and who played what — the player's champion, and
 * everyone's from the scoreboard kept with the curve. Read once the game is
 * final, and again when its result is found later.
 */
export function useGameCurve(game: Readonly<Ref<LibraryGame>>) {
  const { getWinProbability } = useRecordings()
  const { nameOf } = useChampionStatics()

  const data = ref<RecordingWinProbability | null>(null)
  const key = () => finalKey(game.value.recording)
  watch(key, async (asked) => {
    data.value = null
    const id = game.value.recording?.id
    if (!asked || !id) return
    const read = await getWinProbability(id)
    if (key() === asked) data.value = read
  }, { immediate: true })

  return {
    winProbability: computed(() => (data.value ? recapWinProbability(data.value, nameOf) : null)),
    cast: computed(() => momentCast(game.value.championId, data.value)),
  }
}
