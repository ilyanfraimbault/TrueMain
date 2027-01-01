<script setup lang="ts">
import type { TimelineView } from '#common/utils/recording-timeline'
import type { RecapCurvePoint } from '#common/utils/recording-curve'

/**
 * The recap timeline's win-probability lane: the player's side's
 * chance across the video, the half above even tinted in the ally's blue and
 * the half below in the enemy's red. Drawn in the lane's own box, positioned by
 * its parent, which draws the game's events on the line; it lets the pointer
 * through to the track, so a click seeks and a drag cuts a range across this
 * lane as across the others.
 */
const props = defineProps<{
  curve: RecapCurvePoint[]
  lengthMs: number
  /** The window of the video the timeline shows, when zoomed in; the whole video otherwise. */
  view?: TimelineView | null
}>()

/** The SVG's own units: the video's length across, 100 down — stretched to the lane. */
const width = computed(() => Math.max(props.lengthMs, 1))
const x = (videoMs: number) => Math.min(Math.max(videoMs, 0), width.value)
const y = (p: number) => (1 - p) * 100

const line = computed(() => props.curve.map((point, index) => `${index ? 'L' : 'M'}${x(point.videoMs)},${y(point.p)}`).join(' '))
/** The area between the line and even: clipped to each half, it is the ally's lead above and the enemy's below. */
const area = computed(() => {
  const first = props.curve[0]
  const last = props.curve[props.curve.length - 1]
  if (!first || !last) return ''
  return `M${x(first.videoMs)},50 ${line.value.replace(/^M/, 'L')} L${x(last.videoMs)},50 Z`
})

/** The window drawn: the SVG's view box crops the whole curve to it, so the line is never recomputed while zooming. */
const shown = computed(() => props.view ?? { startMs: 0, spanMs: width.value })

const id = useId()
</script>

<template>
  <div class="pointer-events-none relative size-full overflow-x-clip">
    <svg class="absolute inset-0 size-full overflow-visible" :viewBox="`${shown.startMs} 0 ${shown.spanMs} 100`" preserveAspectRatio="none" aria-hidden="true">
      <defs>
        <clipPath :id="`${id}-ally`"><rect x="0" y="0" :width="width" height="50" /></clipPath>
        <clipPath :id="`${id}-enemy`"><rect x="0" y="50" :width="width" height="50" /></clipPath>
      </defs>
      <line x1="0" :x2="width" y1="50" y2="50" class="stroke-white/15" stroke-dasharray="3 3" vector-effect="non-scaling-stroke" />
      <path :d="area" class="fill-ally/20" :clip-path="`url(#${id}-ally)`" />
      <path :d="area" class="fill-enemy/20" :clip-path="`url(#${id}-enemy)`" />
      <path :d="line" class="fill-none stroke-ink-200" stroke-width="1.5" stroke-linejoin="round" vector-effect="non-scaling-stroke" />
    </svg>
  </div>
</template>
