<script setup lang="ts">
import { fakeShell } from '~/utils/shell'
import type { Moment } from '~/types/recordings'
import type { RecapWinProbability } from '#common/utils/recording-curve'
import type { MomentCast } from '#common/utils/recording-moments'
import { momentStart } from '#common/utils/recording-moments'
import { stepRate } from '#common/utils/recording-timeline'

/**
 * A recording's video with the app's own controls. `editable` is the editor's:
 * the video takes the height left over the timeline, where ranges are cut, I and
 * O setting their ends at the playhead. Otherwise it is a game row's: the full
 * width, a picture until it plays, and a bar to seek with. A jump to a moment
 * lands a few seconds before it, so the action is seen building up.
 *
 * Full screen turns the whole player immersive: the shell's window goes full
 * screen (an element's own full screen only fills the webview, not the screen)
 * and the controls and the timeline float over the video, shown while the
 * mouse moves or the video is paused.
 *
 * The playback speed (0.25× to 4×) holds for the rest of the session, across
 * recordings and clips.
 *
 * Keys: Space plays, ← → move 5 s, Shift+← → the previous / next moment, M mutes,
 * < / > slow down / speed up, F toggles full screen, Esc leaves it, I / O set
 * in / out; the timeline adds its zoom keys (`usePlayerShortcuts`).
 */
const props = withDefaults(defineProps<{
  src: string | null
  /** The recording's length as the shell measured it — the moments are placed against it; the video's own length stands in while it is unknown. */
  lengthMs: number | null
  moments: Moment[]
  editable?: boolean
  /** Shown until it plays for the first time. */
  poster?: string | null
  autoplay?: boolean
  drafts?: { key: string, startMs: number, endMs: number }[]
  selected?: string | null
  saved?: { id: string, startMs: number, endMs: number, title: string }[]
  pendingIn?: number | null
  /** The game's win-probability curve on the video, drawn under the moments' lanes. */
  winProbability?: RecapWinProbability | null
  /** The game's champions, for the timeline's events. */
  cast?: MomentCast
}>(), { editable: false, poster: null, autoplay: false, drafts: () => [], selected: null, saved: () => [], pendingIn: null, winProbability: null, cast: undefined })

const emit = defineEmits<{
  create: [startMs: number, endMs: number]
  resize: [key: string, startMs: number, endMs: number]
  select: [key: string | null]
  setIn: [ms: number]
  setOut: [ms: number]
}>()

/** How far before a moment a jump lands. */
const LEAD_MS = 5_000

const root = ref<HTMLElement | null>(null)
const video = ref<HTMLVideoElement | null>(null)
const currentMs = ref(0)
const videoLengthMs = ref<number | null>(null)
const playing = ref(false)
const muted = ref(false)
const failed = ref(false)
/** Played once: the big play button gives way to the controls. */
const started = ref(false)
let stopAt: number | null = null
let raf = 0

const length = computed(() => props.lengthMs ?? videoLengthMs.value ?? 0)
/** In the order a jump lands on them: a marked moment at the start of its 30 s. */
const sorted = computed(() => [...props.moments].sort((a, b) => momentStart(a, LEAD_MS) - momentStart(b, LEAD_MS)))
const devHint = fakeShell

const { immersive, hoveringControls, controlsHidden, wake, exitFullscreen, fullscreen } = useImmersivePlayer(root, playing)
const { rate, applyRate, setRate, rateItems } = usePlaybackRate(video, () => {
  if (immersive.value) wake()
})

watch(() => props.src, () => {
  failed.value = false
  videoLengthMs.value = null
  currentMs.value = 0
  started.value = false
})

function tick() {
  const element = video.value
  if (!element) return
  currentMs.value = element.currentTime * 1000
  if (stopAt !== null && currentMs.value >= stopAt) {
    element.pause()
    stopAt = null
  }
  if (!element.paused) raf = requestAnimationFrame(tick)
}

function onPlay() {
  playing.value = true
  started.value = true
  cancelAnimationFrame(raf)
  raf = requestAnimationFrame(tick)
}
function onPause() {
  playing.value = false
  cancelAnimationFrame(raf)
  tick()
}
function onMetadata() {
  const duration = video.value?.duration
  if (duration && Number.isFinite(duration)) videoLengthMs.value = duration * 1000
  applyRate()
}
onBeforeUnmount(() => cancelAnimationFrame(raf))

function seek(ms: number) {
  const clamped = Math.min(Math.max(ms, 0), length.value)
  currentMs.value = clamped
  stopAt = null
  if (video.value) video.value.currentTime = clamped / 1000
}

function toggle() {
  const element = video.value
  if (!element || failed.value) return
  stopAt = null
  if (element.paused) void element.play()
  else element.pause()
}

/** Play `[startMs, endMs]` once and stop at its end — a range's preview. */
function playRange(startMs: number, endMs: number) {
  seek(startMs)
  stopAt = endMs
  void video.value?.play()
}

/** A few seconds before a moment; a marked moment from the start of its 30 s. */
const jumpTo = (moment: Pick<Moment, 'videoMs'> & Partial<Pick<Moment, 'kind'>>) => seek(momentStart(moment, LEAD_MS))

function nextMoment() {
  const found = sorted.value.find(moment => momentStart(moment, LEAD_MS) > currentMs.value + 500)
  if (found) jumpTo(found)
}
function previousMoment() {
  const found = [...sorted.value].reverse().find(moment => momentStart(moment, LEAD_MS) < currentMs.value - 1_500)
  if (found) jumpTo(found)
  else seek(0)
}

function toggleMute() {
  muted.value = !muted.value
  if (video.value) video.value.muted = muted.value
}

usePlayerShortcuts(root, () => ({
  ' ': toggle,
  arrowleft: () => seek(currentMs.value - 5_000),
  arrowright: () => seek(currentMs.value + 5_000),
  shift_arrowleft: previousMoment,
  shift_arrowright: nextMoment,
  m: toggleMute,
  '<': () => setRate(stepRate(rate.value, -1)),
  '>': () => setRate(stepRate(rate.value, 1)),
  f: () => void fullscreen(),
  // In the editor Esc is the dialog's to answer (`RecordingsEditor`): full screen first, then closing.
  ...(immersive.value && !props.editable ? { escape: () => void exitFullscreen() } : {}),
  ...(props.editable ? { i: () => emit('setIn', currentMs.value), o: () => emit('setOut', currentMs.value) } : {}),
}))

const pause = () => video.value?.pause()

defineExpose({ seek, playRange, jumpTo, pause, currentMs, immersive, exitFullscreen })

/** The events' tooltip draws who killed whom from the app's statics. */
const { nameOf, portraitOf } = useChampionStatics()
const championFace = (championId: number) => ({ name: nameOf(championId), portrait: portraitOf(championId) })
</script>

<template>
  <div class="min-w-0" :class="editable && 'flex min-h-0 flex-col'">
    <!-- Into <body> while immersive: an ancestor's backdrop filter would otherwise pin `fixed` to the page's card.
         Never out of the editor's dialog, which takes no click outside itself. -->
    <Teleport to="body" :disabled="!immersive || editable">
      <div
        ref="root"
        :class="immersive ? ['fixed inset-0 z-50 bg-black', controlsHidden && 'cursor-none'] : ['flex min-w-0 flex-col gap-2', editable && 'min-h-0 flex-1']"
        @mousemove="immersive && wake()"
      >
        <div
          :class="immersive
            ? 'absolute inset-0'
            : ['relative w-full overflow-hidden rounded-lg bg-black ring-1 ring-default', editable ? 'min-h-0 flex-1' : 'aspect-video max-h-[calc(100vh-9rem)]']"
        >
          <video
            v-if="src && !failed"
            ref="video"
            :src="src"
            class="absolute inset-0 size-full object-contain"
            preload="metadata"
            :poster="poster ?? undefined"
            :autoplay="autoplay"
            playsinline
            @click="toggle"
            @play="onPlay"
            @pause="onPause"
            @seeked="tick"
            @loadedmetadata="onMetadata"
            @error="failed = true"
          />
          <div v-else class="flex size-full flex-col items-center justify-center gap-2 px-8 text-center">
            <UIcon name="i-lucide-video-off" class="size-8 text-ink-600" />
            <p class="text-sm text-muted">The video cannot be played.</p>
            <p v-if="devHint" class="text-xs text-dimmed">In <code>npm run dev</code>, set <code>TRUEMAIN_DEV_RECORDING</code> to a local MP4.</p>
          </div>

          <template v-if="!editable && !started && src && !failed">
            <span class="pointer-events-none absolute inset-0 flex items-center justify-center">
              <span class="flex size-14 items-center justify-center rounded-full bg-black/70 text-white">
                <UIcon name="i-lucide-play" class="size-6 translate-x-px" />
              </span>
            </span>
            <span class="pointer-events-none absolute left-2 top-2 flex max-w-[80%] items-center gap-1.5 rounded-md bg-black/70 px-1.5 py-0.5 text-[11px] font-medium text-highlighted">
              <slot name="label" />
            </span>
          </template>
        </div>

        <div
          :class="immersive
            ? ['absolute inset-x-0 bottom-0 flex flex-col gap-2 bg-gradient-to-t from-black/90 via-black/70 to-transparent px-6 pt-16 pb-4 transition-opacity duration-300', controlsHidden && 'pointer-events-none opacity-0']
            : 'contents'"
          @mouseenter="hoveringControls = true"
          @mouseleave="hoveringControls = false"
        >
          <RecapSeekBar v-if="!editable" :length-ms="length" :current-ms="currentMs" @seek="seek" />
          <RecapPlayerControls
            :playing="playing"
            :current-ms="currentMs"
            :length-ms="length"
            :editable="editable"
            :rate="rate"
            :rate-items="rateItems"
            :menu-portal="immersive && root ? root : true"
            :muted="muted"
            :immersive="immersive"
            @toggle="toggle"
            @previous="previousMoment"
            @next="nextMoment"
            @set-in="emit('setIn', currentMs)"
            @set-out="emit('setOut', currentMs)"
            @mute="toggleMute"
            @fullscreen="fullscreen"
          />

          <RecapTimeline
            v-if="editable"
            :length-ms="length"
            :current-ms="currentMs"
            :moments="moments"
            editable
            :drafts="drafts"
            :selected="selected"
            :saved="saved"
            :pending-in="pendingIn"
            :win-probability="winProbability"
            :cast="cast"
            :champion="championFace"
            @seek="seek"
            @moment="jumpTo"
            @create="(start, end) => emit('create', start, end)"
            @resize="(key, start, end) => emit('resize', key, start, end)"
            @select="key => emit('select', key)"
          />
        </div>
      </div>
    </Teleport>
  </div>
</template>
