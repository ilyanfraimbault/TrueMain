import type { Ref } from 'vue'
import type { GameRecording, ReadyClip } from '~/types/recordings'
import { finalKey, hasPlay } from '~/utils/recording-games'
import type { LibraryGame } from '~/utils/recording-games'
import type { ReadyClipRow } from '#common/utils/recording-moments'

/**
 * The plays the shell proposes as clips of one full game (the automatic clips),
 * for the editor to list. None until the game is final — asked again when it
 * becomes so, and when its result comes later — and one is only a file once the player adds it.
 */
export function useReadyClips(game: Ref<LibraryGame>, recording: Ref<GameRecording>) {
  const { getReadyClips, saveClip } = useRecordings()
  const proposed = ref<ReadyClip[]>([])
  const saving = ref<string[]>([])

  const finalNow = () => finalKey(recording.value)
  watch(finalNow, async (asked) => {
    proposed.value = []
    if (!asked) return
    const clips = await getReadyClips(recording.value.id)
    if (finalNow() === asked) proposed.value = clips
  }, { immediate: true })

  const keyOf = (clip: ReadyClip) => `${clip.startMs}-${clip.endMs}`
  const ready = computed<ReadyClipRow[]>(() => proposed.value.map(clip => ({
    key: keyOf(clip),
    title: clip.title,
    startMs: clip.startMs,
    endMs: clip.endMs,
    momentMs: clip.momentMs,
    added: hasPlay(game.value.clips, clip),
    saving: saving.value.includes(keyOf(clip)),
  })))

  async function add(key: string) {
    const clip = proposed.value.find(entry => keyOf(entry) === key)
    if (!clip || saving.value.includes(key)) return
    saving.value = [...saving.value, key]
    await saveClip(recording.value.id, clip.startMs, clip.endMs, clip.title)
    saving.value = saving.value.filter(entry => entry !== key)
  }

  return { ready, add }
}
