<script setup lang="ts">
import type { Moment, MomentCast } from '#common/utils/recording-moments'
import type { RecapWinProbability } from '#common/utils/recording-curve'
import type { EventCluster } from '#common/utils/recording-timeline'
import type { TimelineEvent } from '#common/utils/recording-events'
import { curveAt } from '#common/utils/recording-curve'
import { timelineRows } from '#common/utils/recording-events'
import { isMarked } from '#common/utils/recording-moments'
import {
  TIMELINE_BARE_HEIGHT as BARE_HEIGHT,
  TIMELINE_CURVE_HEIGHT as CURVE_HEIGHT,
  clusterEvents,
  nearestCluster,
  EVENT_CLUSTER_PX,
  TIMELINE_PANEL_TOP as PANEL_TOP,
  viewTicks,
} from '#common/utils/recording-timeline'

/**
 * The recap's timeline: the video's length, the playhead, the ranges being cut,
 * and the events as dots on two rows. Above the track, the player's own:
 * kills, assists, deaths, and in rose gold the moments marked with the mark
 * key, which also draw a line across the panel. On the track, the rest of the
 * game's: the objectives and the turning points between other players, along
 * the win-probability curve when the game has one, on the bare strip
 * otherwise. Blue went the player's side's way, red the enemy's; a tooltip
 * lists them when the pointer passes over their column anywhere on the track,
 * the pointer's own row first. A click seeks, a click on a dot seeks a few
 * seconds before it (to the start of a marked moment's 30 s). When `editable`, a drag across the track draws a new
 * range and a range's handles move its ends. Read-only (a clip's player), a
 * drag scrubs.
 *
 * It zooms like a video editor's timeline: a pinch or Ctrl/⌘/Alt + wheel zooms
 * around the pointer, − / = / \ zoom out, in around the playhead and fit the
 * video back, and the zoom bar under the clock pans and resizes the window.
 * Zoomed in, a wheel pans, the view pages to follow the playhead, and a drag
 * past an edge scrolls it.
 */
interface Range { key: string, startMs: number, endMs: number }

const props = withDefaults(defineProps<{
  lengthMs: number
  currentMs: number
  moments: Moment[]
  editable?: boolean
  drafts?: Range[]
  selected?: string | null
  saved?: { id: string, startMs: number, endMs: number, title: string }[]
  pendingIn?: number | null
  winProbability?: RecapWinProbability | null
  /** The game's champions, to draw who killed whom in the events' tooltip. */
  cast?: MomentCast
  /** A champion's name and square portrait, by id: the host's statics. */
  champion: (championId: number) => { name: string, portrait: string | null }
  /**
   * Opens the events' tooltip on the dot at this instant with no pointer on the
   * track — `/download`'s recap, which plays itself. The pointer wins when there is one.
   */
  eventsAt?: number | null
}>(), {
  editable: false,
  drafts: () => [],
  selected: null,
  saved: () => [],
  pendingIn: null,
  winProbability: null,
  cast: () => ({ playerChampionId: null, champions: new Map() }),
  eventsAt: null,
})

const emit = defineEmits<{
  seek: [ms: number]
  /** An event's dot: the player lands a few seconds before it. */
  moment: [moment: Pick<Moment, 'videoMs'> & Partial<Moment>]
  create: [startMs: number, endMs: number]
  resize: [key: string, startMs: number, endMs: number]
  /** `null`: a click on the bare track, which lets go of the selected range. */
  select: [key: string | null]
}>()

const track = ref<HTMLElement | null>(null)

const { view, zoomed, pct, inView, msAt, setView, zoomStep, onWheel, scrollPastEdge } = useTimelineZoom({
  lengthMs: () => props.lengthMs,
  currentMs: () => props.currentMs,
  track,
  dragging: () => drag.value !== null,
})

/** The track's width, px: how many ms one dot covers at the current zoom. */
const trackWidth = ref(0)
let resizeObserver: ResizeObserver | null = null
onMounted(() => {
  // Read now too: an observer reports only once the page renders, which a hidden window never does.
  trackWidth.value = track.value?.getBoundingClientRect().width ?? 0
  resizeObserver = new ResizeObserver(([entry]) => { trackWidth.value = entry?.contentRect.width ?? 0 })
  if (track.value) resizeObserver.observe(track.value)
})
onBeforeUnmount(() => resizeObserver?.disconnect())
const msPerPx = computed(() => (trackWidth.value ? view.value.spanMs / trackWidth.value : 0))

const rows = computed(() => timelineRows(props.moments, props.winProbability?.turningPoints ?? []))
const clustersOf = (events: TimelineEvent[]) =>
  clusterEvents(events.filter(event => event.videoMs <= props.lengthMs && inView(event.videoMs)), EVENT_CLUSTER_PX * msPerPx.value)
const ownClusters = computed(() => clustersOf(rows.value.own))
const gameClusters = computed(() => clustersOf(rows.value.game))
const marks = computed(() => props.moments.filter(moment => isMarked(moment) && moment.videoMs <= props.lengthMs && inView(moment.videoMs)))

/** The curve's lane when the game has one, a bare strip otherwise. */
const panelHeight = computed(() => (props.winProbability ? CURVE_HEIGHT : BARE_HEIGHT))
const trackHeight = computed(() => `${PANEL_TOP + panelHeight.value}px`)

/** Half the largest dot's width, px. */
const DOT_RADIUS = 6
const ownTop = () => PANEL_TOP / 2
/** On the curve, or in the middle of the bare strip — a whole dot inside the panel, clear of the player's row, when the game is all but decided. */
const gameTop = (cluster: EventCluster) => {
  const down = props.winProbability ? 1 - curveAt(props.winProbability.curve, cluster.ms) : 0.5
  return PANEL_TOP + Math.min(Math.max(panelHeight.value * down, DOT_RADIUS), panelHeight.value - DOT_RADIUS)
}

// Clock labels: the smallest step that keeps about eight across the window.
const ticks = computed(() => viewTicks(view.value))

type Drag =
  | { mode: 'press', x: number, ms: number, range: string | null }
  | { mode: 'create', anchor: number, ms: number }
  | { mode: 'resize', key: string, edge: 'start' | 'end' }
  | { mode: 'scrub' }

const drag = ref<Drag | null>(null)
const hoverMs = ref<number | null>(null)
/** The pointer is over the panel, not the player's row above it. */
const overPanel = ref(false)
/** The events under the pointer, wherever it is on the track: its column, a dot's width either side, its own row's first. */
const pointedMs = computed(() => hoverMs.value ?? props.eventsAt)
const hovered = computed(() => {
  const ms = pointedMs.value
  if (ms === null || drag.value) return null
  const near = (clusters: EventCluster[]) => nearestCluster(clusters, ms, EVENT_CLUSTER_PX * msPerPx.value)
  return hoverMs.value !== null && overPanel.value
    ? near(gameClusters.value) ?? near(ownClusters.value)
    : near(ownClusters.value) ?? near(gameClusters.value)
})
const ghost = computed(() => (drag.value?.mode === 'create'
  ? { startMs: Math.min(drag.value.anchor, drag.value.ms), endMs: Math.max(drag.value.anchor, drag.value.ms) }
  : null))

function onDown(event: PointerEvent) {
  if (event.button !== 0) return
  const target = event.target as HTMLElement
  const handle = target.closest<HTMLElement>('[data-handle]')
  const range = target.closest<HTMLElement>('[data-range]')
  ;(event.currentTarget as HTMLElement).setPointerCapture(event.pointerId)
  if (handle && props.editable) {
    drag.value = { mode: 'resize', key: handle.dataset.key!, edge: handle.dataset.handle as 'start' | 'end' }
    emit('select', handle.dataset.key!)
  }
  else if (!props.editable || target.closest('[data-playhead]')) {
    drag.value = { mode: 'scrub' }
    emit('seek', msAt(event.clientX))
  }
  else {
    drag.value = { mode: 'press', x: event.clientX, ms: msAt(event.clientX), range: range?.dataset.range ?? null }
  }
}

function onMove(event: PointerEvent) {
  hoverMs.value = msAt(event.clientX)
  overPanel.value = event.clientY - (event.currentTarget as HTMLElement).getBoundingClientRect().top >= PANEL_TOP
  const current = drag.value
  if (!current) return
  if (current.mode !== 'press') scrollPastEdge(event.clientX)
  const ms = msAt(event.clientX)
  if (current.mode === 'press' && Math.abs(event.clientX - current.x) > 4) drag.value = { mode: 'create', anchor: current.ms, ms }
  else if (current.mode === 'create') drag.value = { ...current, ms }
  else if (current.mode === 'scrub') emit('seek', ms)
  else if (current.mode === 'resize') {
    const range = props.drafts.find(entry => entry.key === current.key)
    if (!range) return
    if (current.edge === 'start') emit('resize', range.key, Math.min(ms, range.endMs), range.endMs)
    else emit('resize', range.key, range.startMs, Math.max(ms, range.startMs))
  }
}

function onUp(event: PointerEvent) {
  const current = drag.value
  drag.value = null
  if (!current) return
  if (current.mode === 'create') emit('create', Math.min(current.anchor, current.ms), Math.max(current.anchor, current.ms))
  else if (current.mode === 'press') {
    if (props.editable) emit('select', current.range)
    emit('seek', msAt(event.clientX))
  }
}

function onJump(event: TimelineEvent) {
  emit('moment', event.moment ?? { videoMs: event.videoMs })
}
</script>

<template>
  <div class="select-none">
    <div class="flex gap-2">
      <RecapTimelineLegend :height="trackHeight" :curve="!!winProbability" />

      <div
        ref="track"
        class="relative min-w-0 flex-1 touch-none"
        :class="[editable ? 'cursor-crosshair' : 'cursor-pointer', zoomed && 'overflow-x-clip']"
        :style="{ height: trackHeight }"
        @wheel="onWheel"
        @pointerdown="onDown"
        @pointermove="onMove"
        @pointerup="onUp"
        @pointercancel="drag = null"
        @pointerleave="hoverMs = null"
      >
        <RecapTimelineEvents :clusters="ownClusters" :view="view" :hovered="hovered" :top="ownTop" @jump="onJump" />

        <div class="absolute inset-x-0 overflow-hidden rounded-md bg-muted ring-1 ring-default" :style="{ top: `${PANEL_TOP}px`, height: `${panelHeight}px` }">
          <div class="absolute inset-y-0 left-0 bg-white/[0.035]" :style="{ width: pct(currentMs) }" />
          <div v-for="at in ticks" :key="`grid-${at}`" class="absolute inset-y-0 w-px bg-white/[0.04]" :style="{ left: pct(at) }" />
          <div v-if="hoverMs !== null && !drag" class="absolute inset-y-0 w-px" :class="hovered ? 'bg-white/30' : 'bg-white/15'" :style="{ left: pct(hoverMs) }" />
          <div v-for="mark in marks" :key="`mark-${mark.videoMs}`" class="absolute inset-y-0 w-px bg-primary/60" :style="{ left: pct(mark.videoMs) }" />
          <div
            v-for="clip in saved"
            :key="clip.id"
            class="absolute bottom-0 h-1 rounded-full bg-gold/70"
            :style="{ left: pct(clip.startMs), width: `calc(${pct(clip.endMs)} - ${pct(clip.startMs)})` }"
            :title="`Saved: ${clip.title}`"
          />
        </div>

        <!-- Ranges being cut: a band across every lane with a handle at each end. -->
        <div
          v-for="range in drafts"
          :key="range.key"
          :data-range="range.key"
          class="absolute rounded-md ring-1 transition-colors"
          :class="range.key === selected ? 'bg-primary/20 ring-primary' : 'bg-primary/10 ring-primary/40 hover:bg-primary/15'"
          :style="{ top: `${PANEL_TOP}px`, height: `${panelHeight}px`, left: pct(range.startMs), width: `calc(${pct(range.endMs)} - ${pct(range.startMs)})` }"
        >
          <template v-if="editable">
            <span v-if="inView(range.startMs)" data-handle="start" :data-key="range.key" class="absolute -left-1 inset-y-0 w-2 cursor-ew-resize rounded-sm bg-primary" :class="range.key !== selected && 'opacity-50'" />
            <span v-if="inView(range.endMs)" data-handle="end" :data-key="range.key" class="absolute -right-1 inset-y-0 w-2 cursor-ew-resize rounded-sm bg-primary" :class="range.key !== selected && 'opacity-50'" />
          </template>
        </div>
        <div v-if="ghost" class="pointer-events-none absolute rounded-md bg-primary/20 ring-1 ring-primary" :style="{ top: `${PANEL_TOP}px`, height: `${panelHeight}px`, left: pct(ghost.startMs), width: `calc(${pct(ghost.endMs)} - ${pct(ghost.startMs)})` }" />
        <div v-if="pendingIn !== null && inView(pendingIn)" class="pointer-events-none absolute bottom-0 border-l-2 border-dashed border-primary" :style="{ top: `${PANEL_TOP - 4}px`, left: pct(pendingIn) }" title="In point" />

        <RecapWinProbabilityLane
          v-if="winProbability"
          class="absolute inset-x-0"
          :style="{ top: `${PANEL_TOP}px`, height: `${CURVE_HEIGHT}px` }"
          :curve="winProbability.curve"
          :length-ms="lengthMs"
          :view="view"
        />
        <RecapTimelineEvents :clusters="gameClusters" :view="view" :hovered="hovered" :top="gameTop" @jump="onJump" />

        <RecapTimelineTooltip v-if="hovered" :cluster="hovered" :view="view" :cast="cast" :champion="champion" />

        <div v-if="inView(currentMs)" data-playhead class="absolute bottom-0 z-20 w-0.5 -translate-x-1/2 cursor-ew-resize bg-inverted" :style="{ top: `${PANEL_TOP - 6}px`, left: pct(currentMs) }">
          <span class="absolute -left-[5px] -top-1.5 size-3 rounded-full bg-inverted ring-2 ring-(--ui-bg)" />
        </div>
      </div>
    </div>

    <RecapTimelineClock :ticks="ticks" :view="view" :hover-ms="hoverMs" />

    <RecapTimelineNavigator class="mt-1.5" :view="view" :length-ms="lengthMs" :current-ms="currentMs" @update:view="setView" @zoom="zoomStep" />
  </div>
</template>
