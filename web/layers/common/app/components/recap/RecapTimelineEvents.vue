<script setup lang="ts">
import type { EventCluster, TimelineView } from '#common/utils/recording-timeline'
import type { TimelineEvent } from '#common/utils/recording-events'
import { eventLabel } from '#common/utils/recording-events'
import { formatClock } from '#common/utils/recording-moments'
import { viewPercent } from '#common/utils/recording-timeline'

/**
 * One row of the timeline's events: one dot per event, blue when it went
 * the player's side's way, red when it went the enemy's — events too close to
 * tell apart on screen share a dot, split in both colours when they went both
 * ways. What they are reads in the hovered cluster's tooltip
 * (`RecapTimelineTooltip`). A click on a dot seeks a few seconds before its
 * first event.
 */
defineProps<{
  /** In view, in order. */
  clusters: EventCluster[]
  view: TimelineView
  /** The cluster under the pointer. */
  hovered: EventCluster | null
  /** A dot's centre from the top of the track, px. */
  top: (cluster: EventCluster) => number
}>()

const emit = defineEmits<{ jump: [event: TimelineEvent] }>()

const SIDE_DOT: Record<EventCluster['side'], string> = {
  ally: 'bg-ally',
  enemy: 'bg-enemy',
  mixed: 'bg-[linear-gradient(90deg,var(--color-ally)_50%,var(--color-enemy)_50%)]',
  marked: 'bg-primary',
}

const describe = (cluster: EventCluster) =>
  cluster.events.map(event => `${eventLabel(event)} at ${formatClock(event.videoMs)}`).join(', ')
</script>

<template>
  <button
    v-for="cluster in clusters"
    :key="cluster.ms"
    type="button"
    class="absolute -translate-1/2 rounded-full ring-2 ring-(--ui-bg) transition-transform"
    :class="[SIDE_DOT[cluster.side], cluster.events.length > 1 ? 'size-3' : 'size-2.5', cluster === hovered && 'z-10 scale-150']"
    :style="{ left: viewPercent(view, cluster.ms), top: `${top(cluster)}px` }"
    :aria-label="describe(cluster)"
    @pointerdown.stop
    @click="emit('jump', cluster.events[0]!)"
  />
</template>
