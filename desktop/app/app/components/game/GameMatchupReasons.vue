<script setup lang="ts">
import { formatCount } from '#shared/utils/counts'
import { formatSigned } from '#shared/utils/deltas'
import { formatPercentage } from '#shared/utils/percentages'
import type { BoardSeat } from '~/utils/game-board'
import { seatName } from '~/utils/game-board'
import type { LaneEdge } from '~/utils/lane-edge'
import { laneParts } from '~/utils/lane-edge'
import { formBasis } from '~/utils/lane-matchup'

/**
 * What the lane's chance is made of: the two champions' head-to-head on
 * TrueMain, then the points each player's last games on their champion move it
 * by. Read from the favoured champion's side, so the parts lead to its percent.
 */
const props = defineProps<{ edge: LaneEdge, ally: BoardSeat, enemy: BoardSeat }>()

const { nameOf } = useChampionStatics()

const championOf = (seat: BoardSeat) => (seat.championId === null ? 'their champion' : nameOf(seat.championId))
const parts = computed(() => laneParts(props.edge))
const title = computed(() => (props.edge.side === 'even'
  ? 'Why the lane is even'
  : `Why ${formatPercentage(props.edge.share, 0)} for ${championOf(props.edge.side === 'enemy' ? props.enemy : props.ally)}`))

const reasons = computed(() => {
  const player = (seat: BoardSeat, points: number) => ({
    pending: seat.line?.kind === 'known' && seat.line.laning.state === 'pending',
    value: `${formatSigned(points)} pts`,
    moves: points !== 0,
    basis: formBasis(seat, seatName(seat, championOf(seat)), championOf(seat)),
  })
  return [
    {
      pending: false,
      value: `${parts.value.matchup}%`,
      moves: true,
      basis: props.edge.matchupGames ? `Matchup, ${formatCount(props.edge.matchupGames)} games` : 'Starts even, no matchup data',
    },
    player(props.ally, parts.value.ally),
    player(props.enemy, parts.value.enemy),
  ]
})
</script>

<template>
  <div class="border-t border-default pt-2">
    <h3 class="text-center text-[13px] font-semibold text-highlighted">{{ title }}</h3>
    <ul class="mt-1.5 grid grid-cols-3 gap-2 text-center">
      <li v-for="(reason, index) in reasons" :key="index" class="min-w-0">
        <USkeleton v-if="reason.pending" class="mx-auto my-1 h-3.5 w-12" />
        <p v-else class="text-sm font-semibold tabular-nums" :class="reason.moves ? 'text-highlighted' : 'text-dimmed'">{{ reason.value }}</p>
        <UTooltip :text="reason.basis">
          <p class="line-clamp-2 h-8 text-xs leading-4 text-muted">{{ reason.basis }}</p>
        </UTooltip>
      </li>
    </ul>
  </div>
</template>
