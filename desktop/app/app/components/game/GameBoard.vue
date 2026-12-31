<script setup lang="ts">
import type { BoardRow } from '~/utils/game-board'
import { hasMatchup } from '~/utils/game-board'
import type { LaneEdge } from '~/utils/lane-edge'
import { positionLabel } from '#shared/utils/positions'

/**
 * The ten players, a lane per row, ours on the left and theirs mirrored on the
 * right, with the side each lane favours between them. Pointing at a row, or
 * tabbing to it, names it as `pointed`; leaving the board clears it — the whole
 * board, so moving from one row to the next never passes through none.
 */
withDefaults(defineProps<{
  rows: BoardRow[]
  edges: Map<string, LaneEdge>
  sides: { ally: string, enemy: string }
  reading?: boolean
  clock?: number | null
}>(), { reading: false, clock: null })

const pointed = defineModel<string | null>('pointed', { default: null })

const rowLabel = (row: BoardRow) => `Show the ${positionLabel(row.lane, { short: true }) ?? 'lane'} matchup`
</script>

<template>
  <section class="surface @container shrink-0 overflow-hidden rounded-xl" aria-label="Players">
    <div class="grid grid-cols-[minmax(0,1fr)_4rem_minmax(0,1fr)] items-center gap-x-1 border-b border-default px-3 py-1.5 text-xs font-medium text-muted">
      <div class="flex justify-between">
        <span class="font-semibold text-ally">{{ sides.ally }}</span>
        <span>Last 10 games</span>
      </div>
      <span class="text-center">Lane</span>
      <div class="flex justify-between">
        <span>Last 10 games</span>
        <span class="font-semibold text-enemy">{{ sides.enemy }}</span>
      </div>
    </div>

    <ul class="divide-y divide-default" @mouseleave="pointed = null">
      <li
        v-for="row in rows"
        :key="row.key"
        class="relative grid h-[3.125rem] grid-cols-[minmax(0,1fr)_4rem_minmax(0,1fr)] items-center gap-x-1 px-3"
        :class="pointed === row.key && hasMatchup(row) && 'bg-elevated/60'"
        @mouseenter="pointed = row.key"
        @focusin="pointed = row.key"
        @focusout="pointed = null"
      >
        <!-- The keyboard's way to the row's matchup, under its content. -->
        <button v-if="hasMatchup(row)" type="button" class="absolute inset-0 cursor-default outline-none focus-visible:ring-1 focus-visible:ring-inset focus-visible:ring-primary" :aria-label="rowLabel(row)" />
        <GameBoardPlayer :seat="row.ally" :reading="reading" :clock="clock" class="relative" />
        <GameLaneEdge v-if="row.lane && edges.get(row.lane)" :edge="edges.get(row.lane)!" class="relative" />
        <span v-else />
        <GameBoardPlayer :seat="row.enemy" :reading="reading" :clock="clock" mirrored class="relative" />
      </li>
    </ul>
  </section>
</template>
