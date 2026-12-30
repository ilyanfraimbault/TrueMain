<script setup lang="ts">
import { type GameRecording, type Moment, type RecordingWinProbability, youtubeUrl } from '~/types/recordings'
import type { LibraryGame } from '~/utils/recording-games'
import type { ReadyClipRow } from '#common/utils/recording-moments'
import { momentCast } from '#common/utils/recording-moments'
import { recapWinProbability } from '~/utils/recording-win-probability'
import { clipOrigin } from '~/utils/auto-clips'

/**
 * The editor of a recorded game: the video over the game's timeline, with the
 * player's kills, deaths and assists, the objectives and, once the game is
 * final, its win-probability curve; beside them the clips — several ranges cut
 * by hand, each named and saved as its own video — the plays proposed as clips
 * and the moments to jump to.
 */
const props = defineProps<{ game: LibraryGame, recording: GameRecording, clipId: string | null }>()
const emit = defineEmits<{ close: [] }>()

const { fileSrc, getWinProbability } = useRecordings()
const { nameOf } = useChampionStatics()

const recording = computed(() => props.recording)
const src = computed(() => fileSrc(props.recording.videoPath))

const curveData = ref<RecordingWinProbability | null>(null)
watch(() => [props.recording.id, props.recording.status] as const, async ([id, status]) => {
  curveData.value = null
  if (status !== 'ready') return
  const data = await getWinProbability(id)
  if (id === props.recording.id) curveData.value = data
}, { immediate: true })
const winProbability = computed(() => (curveData.value ? recapWinProbability(curveData.value, nameOf) : null))
/** Who played what: the player's champion, and everyone's from the scoreboard kept with the curve. */
const cast = computed(() => momentCast(props.game.championId, curveData.value))

const player = ref<{
  seek: (ms: number) => void
  playRange: (start: number, end: number) => void
  jumpTo: (moment: Pick<Moment, 'videoMs'>) => void
  exitFullscreen: () => Promise<void>
  immersive: boolean
  currentMs: number
} | null>(null)
const currentMs = computed(() => player.value?.currentMs ?? 0)

const length = computed(() => props.recording.durationMs ?? 0)
const { drafts, selected, pendingIn, add, adjust, resize, rename, remove, setIn, setOut, save, saveAll } = useRecapDrafts(recording, length)
const { ready, add: addReady } = useReadyClips(toRef(props, 'game'), recording)
const readyEmpty = computed(() => (props.recording.status === 'ready'
  ? 'None of the plays you chose in the recording settings happened in this game.'
  : 'They come with the result.'))

// A clip whose range is being adjusted shows as the range, not twice.
const savedRanges = computed(() => props.game.clips
  .filter(clip => !drafts.value.some(draft => draft.replaces === clip.id))
  .map(({ id, startMs, endMs, title }) => ({ id, startMs, endMs, title })))
const savedRows = computed(() => props.game.clips.map(clip => ({
  id: clip.id,
  title: clip.title,
  favorite: clip.favorite,
  durationMs: clip.durationMs,
  origin: clipOrigin(clip),
  adjustable: !youtubeUrl(clip.video),
})))

function select(key: string) {
  selected.value = key
  const draft = drafts.value.find(entry => entry.key === key)
  if (draft) player.value?.seek(draft.startMs)
}

function preview(key: string) {
  const draft = drafts.value.find(entry => entry.key === key)
  if (!draft) return
  selected.value = key
  player.value?.playRange(draft.startMs, draft.endMs)
}

function playSaved(id: string) {
  const clip = props.game.clips.find(entry => entry.id === id)
  if (clip) player.value?.playRange(clip.startMs, clip.endMs)
}

function playReady(key: string) {
  const clip = ready.value.find(entry => entry.key === key)
  if (clip) player.value?.playRange(clip.startMs, clip.endMs)
}

function adjustClip(id: string) {
  const clip = props.game.clips.find(entry => entry.id === id)
  if (!clip) return
  adjust(clip)
  player.value?.seek(clip.startMs)
}
onMounted(() => props.clipId && adjustClip(props.clipId))

/** The frame at the play: the file itself, held there — nothing is written to disk for a proposal. */
const stillSrc = (clip: ReadyClipRow) => (src.value ? `${src.value}#t=${(clip.momentMs / 1000).toFixed(1)}` : null)

const deleting = ref(false)

defineExpose({
  /** Whether there was a full screen to leave. */
  leaveFullscreen: () => {
    if (!player.value?.immersive) return false
    void player.value.exitFullscreen()
    return true
  },
})
</script>

<template>
  <div class="flex min-h-0 flex-1 flex-col gap-3">
    <RecapHeader :game="game" :recording="recording" @delete="deleting = true" @close="emit('close')" />

    <div class="grid min-h-0 flex-1 grid-cols-[minmax(0,1fr)_17rem] gap-4">
      <RecapPlayer
        ref="player"
        :src="src"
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
        :ready="ready"
        :ready-empty="readyEmpty"
        @select="select"
        @rename="rename"
        @preview="preview"
        @remove="remove"
        @save="save"
        @save-all="saveAll"
        @play="playSaved"
        @play-ready="playReady"
        @add-ready="addReady"
        @adjust="adjustClip"
        @jump="moment => player?.jumpTo(moment)"
      >
        <template #still="{ clip }">
          <video v-if="stillSrc(clip)" :src="stillSrc(clip)!" class="size-full object-cover" preload="metadata" muted playsinline aria-hidden="true" tabindex="-1" />
        </template>
      </RecapSidePanel>
    </div>

    <RecordingsDeleteGame v-model:open="deleting" :game="game" @deleted="emit('close')" />
  </div>
</template>
