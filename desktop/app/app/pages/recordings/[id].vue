<script setup lang="ts">
import { type Clip, type GameRecording, type Moment, type RecordingWinProbability, youtubeUrl } from '~/types/recordings'
import { momentCast } from '#common/utils/recording-moments'
import { recapWinProbability } from '~/utils/recording-win-probability'
import { clipOrigin } from '~/utils/auto-clips'

/**
 * The recap of a recorded game: the video, the game's timeline under
 * it with the player's kills, deaths and assists and the objectives, and the
 * clips cut from it by hand — several ranges, each named and saved as its own
 * video — beside it; then the call on the full game, kept or deleted. A game
 * finalised from its timeline also gets its win-probability curve under the
 * moments and its turning points beside them. The end
 * of a recorded game opens it (the shell's recap event, `useRecordings`); the
 * Recordings page and the dashboard's "Watch" open it later.
 */
const route = useRoute()
const router = useRouter()
const { library, loadState, fileSrc, getRecording, getWinProbability, deleteRecording } = useRecordings()
const { nameOf } = useChampionStatics()

const id = computed(() => String(route.params.id))
const fetched = ref<GameRecording | null>(null)
const missing = ref(false)

const recording = computed<GameRecording | null>(() =>
  library.value?.games.find(game => game.id === id.value) ?? (fetched.value?.id === id.value ? fetched.value : null))

// Opened before the library was read (straight from the end of a game): ask for this one.
watch([id, () => library.value, loadState], async () => {
  if (recording.value || loadState.value === 'pending') return
  try {
    fetched.value = await getRecording(id.value)
    missing.value = false
  }
  catch {
    missing.value = true
  }
}, { immediate: true })

// Read once the game is final: a recording still waiting for the match history has none yet.
const curveData = ref<RecordingWinProbability | null>(null)
watch(() => [id.value, recording.value?.status] as const, async ([current, status]) => {
  curveData.value = null
  if (status !== 'ready') return
  const data = await getWinProbability(current)
  if (current === id.value) curveData.value = data
}, { immediate: true })
const winProbability = computed(() => (curveData.value ? recapWinProbability(curveData.value, nameOf) : null))
/** Who played what: the player's champion, and everyone's from the scoreboard kept with the curve. */
const cast = computed(() => momentCast(recording.value?.championId ?? null, curveData.value))

const length = computed(() => recording.value?.durationMs ?? 0)
const saved = computed(() => (library.value?.clips.filter(clip => clip.recordingId === id.value) ?? []).sort((a, b) => a.startMs - b.startMs))

const player = ref<{ seek: (ms: number) => void, playRange: (start: number, end: number) => void, jumpTo: (moment: Pick<Moment, 'videoMs'>) => void, currentMs: number } | null>(null)
const playerLength = computed(() => length.value)
const { drafts, selected, pendingIn, add, adjust, resize, rename, remove, setIn, setOut, save, saveAll } = useRecapDrafts(recording, playerLength)
// A clip whose range is being adjusted shows as the range, not twice.
const savedRanges = computed(() => saved.value
  .filter(clip => !drafts.value.some(draft => draft.replaces === clip.id))
  .map(clip => ({ id: clip.id, startMs: clip.startMs, endMs: clip.endMs, title: clip.title })))
const currentMs = computed(() => player.value?.currentMs ?? 0)
/** The saved clips as the side panel lists them: where each came from, its page, whether its range can move. */
const savedRows = computed(() => saved.value.map(clip => ({
  id: clip.id,
  title: clip.title,
  favorite: clip.favorite,
  durationMs: clip.durationMs,
  origin: clipOrigin(clip),
  to: `/recordings/clips/${encodeURIComponent(clip.id)}`,
  adjustable: !youtubeUrl(clip.video),
})))

function preview(key: string) {
  const draft = drafts.value.find(entry => entry.key === key)
  if (!draft) return
  selected.value = key
  player.value?.playRange(draft.startMs, draft.endMs)
}

function adjustClip(clipId: string) {
  const clip: Clip | undefined = saved.value.find(entry => entry.id === clipId)
  if (!clip) return
  adjust(clip)
  player.value?.seek(clip.startMs)
}

const confirming = ref(false)
async function removeGame() {
  if (await deleteRecording(id.value)) void router.push('/recordings')
}

const note = computed(() => {
  switch (recording.value?.status) {
    case 'recording': return { title: 'This game is still being recorded', description: 'The video and its moments fill in once the game ends.' }
    case 'processing': return {
      title: 'The highlights are still being finalised',
      description: recording.value.highlightsSource === 'live'
        ? 'The moments shown were noted live during the game; the match history\'s will replace them shortly.'
        : 'They fill in once the match history has the game.',
    }
    default: return null
  }
})
</script>

<template>
  <div v-if="recording" class="flex h-full flex-col gap-3 overflow-y-auto p-4">
    <RecapHeader :recording="recording" @delete="confirming = true" />

    <UAlert
      v-if="note"
      color="neutral"
      variant="subtle"
      class="shrink-0"
      icon="i-lucide-loader-circle"
      :title="note.title"
      :description="note.description"
      :ui="{ root: 'py-2', title: 'text-xs', description: 'text-xs' }"
    />

    <div class="grid min-h-0 flex-1 grid-cols-[minmax(0,1fr)_16rem] gap-4">
      <RecapPlayer
        ref="player"
        :src="fileSrc(recording.videoPath)"
        :length-ms="recording.durationMs"
        :moments="recording.moments"
        editable
        :drafts="drafts"
        :selected="selected"
        :saved="savedRanges"
        :pending-in="pendingIn"
        :win-probability="winProbability"
        :cast="cast"
        @create="add"
        @resize="resize"
        @select="key => (selected = key)"
        @set-in="setIn"
        @set-out="setOut"
      />
      <RecapSidePanel
        :drafts="drafts"
        :selected="selected"
        :saved="savedRows"
        :moments="recording.moments"
        :current-ms="currentMs"
        :turning-points="winProbability?.turningPoints"
        @select="key => { selected = key; player?.seek(drafts.find(draft => draft.key === key)?.startMs ?? currentMs) }"
        @rename="rename"
        @preview="preview"
        @remove="remove"
        @save="save"
        @save-all="saveAll"
        @adjust="adjustClip"
        @jump="moment => player?.jumpTo(moment)"
      />
    </div>

    <RecordingsConfirm
      v-model:open="confirming"
      title="Delete the full game?"
      :description="saved.length
        ? `Its video is removed from your disk. The ${saved.length} clip${saved.length === 1 ? '' : 's'} you saved from it stay${saved.length === 1 ? 's' : ''}.`
        : 'Its video is removed from your disk. Save the clips you want first: unsaved ranges are lost.'"
      confirm-label="Delete full game"
      @confirm="removeGame"
    />
  </div>

  <div v-else-if="missing" class="flex h-full items-center justify-center">
    <UEmpty
      icon="i-lucide-film"
      title="This full game is no longer on disk"
      description="It was deleted, or freed to stay within the disk budget. The clips saved from it are still in Recordings."
      :actions="[{ label: 'Recordings', icon: 'i-lucide-arrow-left', color: 'neutral', variant: 'outline', to: '/recordings' }]"
      variant="naked"
    />
  </div>

  <div v-else class="flex h-full items-center justify-center">
    <UIcon name="i-lucide-loader-circle" class="size-6 text-dimmed" />
  </div>
</template>
