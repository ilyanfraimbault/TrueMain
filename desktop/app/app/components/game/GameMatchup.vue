<script setup lang="ts">
import { getPositionIconUrl } from '#shared/utils/ddragon'
import { positionLabel } from '#shared/utils/positions'
import type { BoardSeat, MatchupRow } from '~/utils/game-board'
import type { LaneEdge } from '~/utils/lane-edge'

/**
 * One lane, player against player: their last ten games on either side, their
 * figures on the champion between them, and what the lane's chance is made of.
 */
defineProps<{
  row: MatchupRow
  edge: LaneEdge | null
}>()

const { nameOf } = useChampionStatics()

const championOf = (seat: BoardSeat) => (seat.championId === null ? '' : nameOf(seat.championId))
</script>

<template>
  <section class="surface shrink-0 rounded-xl" aria-label="Matchup">
    <header class="flex h-9 items-center justify-center gap-2 border-b border-default">
      <img :src="getPositionIconUrl(row.lane)" alt="" class="size-4 opacity-80">
      <h2 class="text-sm font-semibold text-highlighted">{{ championOf(row.ally) }} vs {{ championOf(row.enemy) }}</h2>
      <span class="text-[13px] text-muted">{{ row.ally.isMe ? 'Your lane' : positionLabel(row.lane, { short: true }) }}</span>
    </header>
    <div class="grid grid-cols-[minmax(0,1fr)_minmax(0,1.3fr)_minmax(0,1fr)] gap-x-5 px-3.5 pb-2 pt-1.5">
      <GameMatchupGames :seat="row.ally" />
      <div class="flex min-w-0 flex-col justify-between gap-2 py-1.5">
        <GameMatchupFigures :ally="row.ally" :enemy="row.enemy" />
        <GameMatchupReasons v-if="edge" :edge="edge" :ally="row.ally" :enemy="row.enemy" />
      </div>
      <GameMatchupGames :seat="row.enemy" mirrored />
    </div>
  </section>
</template>
