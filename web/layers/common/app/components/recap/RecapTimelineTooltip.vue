<script setup lang="ts">
import type { MomentCast } from '#common/utils/recording-moments'
import type { EventCluster, TimelineView } from '#common/utils/recording-timeline'
import { eventDuel, eventLabel } from '#common/utils/recording-events'
import { formatClock, momentIconUrl } from '#common/utils/recording-moments'
import { viewPercent } from '#common/utils/recording-timeline'
import { formatSwingPoints } from '#common/utils/win-probability-swing'

/**
 * What a dot of the timeline holds, above the track: a kill as its killer's
 * champion, the kill's glyph and its victims', an objective as the game's
 * minimap icon of it (the drake's element), and for a turning point how far
 * it moved the player's side's chance to win.
 */
const props = defineProps<{
  cluster: EventCluster
  view: TimelineView
  cast: MomentCast
  /** A champion's name and square portrait, by id: the host's statics. */
  champion: (championId: number) => { name: string, portrait: string | null }
}>()

const SIDE_TEXT = { ally: 'text-ally', enemy: 'text-enemy', marked: 'text-primary' } as const
const SIDE_RING = { ally: 'ring-ally', enemy: 'ring-enemy', marked: 'ring-primary' } as const
const OTHER_SIDE = { ally: 'enemy', enemy: 'ally', marked: 'marked' } as const

const rows = computed(() => props.cluster.events.map(event => ({
  event,
  side: event.side,
  kind: event.moment?.kind ?? event.swing?.icon ?? 'kill',
  duel: eventDuel(event, props.cast),
  icon: event.moment && momentIconUrl(event.moment),
  // A death reads in the plain colour: its row is the player's own.
  theirs: event.side === 'enemy' && event.moment?.kind !== 'death',
})))

/** As far along the tooltip as the dot is along the track, so a wide one never spills past either end. */
const shift = computed(() => `translateX(${-((props.cluster.ms - props.view.startMs) / props.view.spanMs) * 100}%)`)
</script>

<template>
  <div
    role="tooltip"
    class="pointer-events-none absolute bottom-full z-30 mb-1.5 w-max min-w-40 rounded-md bg-ink-950/95 px-2 py-1.5 text-xs shadow-lg ring-1 ring-default backdrop-blur"
    :style="{ left: viewPercent(view, cluster.ms), transform: shift }"
  >
    <ul class="grid grid-cols-[auto_1fr_auto] items-center gap-x-2 gap-y-1.5">
      <li v-for="({ event, side, kind, duel, icon, theirs }, index) in rows" :key="index" class="contents whitespace-nowrap">
        <span v-if="duel" class="flex shrink-0 items-center gap-1">
          <img
            v-if="duel.killer && champion(duel.killer).portrait"
            :src="champion(duel.killer).portrait!"
            :alt="champion(duel.killer).name"
            class="size-5 rounded ring-1"
            :class="SIDE_RING[side]"
          >
          <RecapMomentIcon :kind="kind" class="size-3.5" :class="SIDE_TEXT[side]" />
          <img
            v-for="victim in duel.victims"
            :key="victim"
            :src="champion(victim).portrait ?? undefined"
            :alt="champion(victim).name"
            class="size-5 rounded ring-1"
            :class="SIDE_RING[OTHER_SIDE[side]]"
          >
        </span>
        <img v-else-if="icon" :src="icon" alt="" class="size-5 shrink-0 object-contain">
        <RecapMomentIcon v-else :kind="kind" class="size-3.5 shrink-0" :class="SIDE_TEXT[side]" />
        <span class="whitespace-nowrap" :class="theirs ? 'text-enemy' : 'text-highlighted'">
          {{ eventLabel(event) }}
          <span v-if="event.swing" class="pl-1 tabular-nums text-muted">{{ formatSwingPoints(event.swing.delta) }} pts win chance</span>
        </span>
        <span class="pl-3 text-right tabular-nums text-dimmed">{{ formatClock(event.videoMs) }}</span>
      </li>
    </ul>
  </div>
</template>
