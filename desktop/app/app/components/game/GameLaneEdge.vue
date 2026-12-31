<script setup lang="ts">
import { formatPercentage } from '#shared/utils/percentages'
import type { LaneEdge } from '~/utils/lane-edge'

/**
 * The arrow between a lane's two players: towards the side the lane
 * favours — ours on the left — with that side's chance; doubled from a clear
 * edge on. What it is made of is in the matchup under the board.
 */
const props = defineProps<{ edge: LaneEdge }>()

/** From this chance on the arrow doubles. */
const CLEAR_EDGE = 0.6

const icon = computed(() => {
  const { side, share } = props.edge
  if (side === 'even') return 'i-lucide-equal'
  const strong = share >= CLEAR_EDGE
  if (side === 'ally') return strong ? 'i-lucide-chevrons-left' : 'i-lucide-chevron-left'
  return strong ? 'i-lucide-chevrons-right' : 'i-lucide-chevron-right'
})

const tone = computed(() => {
  const { side } = props.edge
  return side === 'ally' ? 'text-ally' : side === 'enemy' ? 'text-enemy' : 'text-muted'
})
</script>

<template>
  <span class="flex items-center justify-center" :class="[tone, edge.side === 'enemy' && 'flex-row-reverse']">
    <UIcon :name="icon" class="size-4 shrink-0" />
    <span class="text-[13px] font-semibold tabular-nums">{{ formatPercentage(edge.side === 'even' ? 0.5 : edge.share, 0) }}</span>
  </span>
</template>
