<script setup lang="ts">
import type { LpMove } from '~/utils/lp-history'
import { formatSigned } from '#shared/utils/deltas'

// The LP the latest measured Solo/Duo games moved, newest last, under the
// ranked card's curve (`latestLpMoves`). In the result's blue and
// red, as on the match rows: each move is what one game was worth.
defineProps<{ moves: readonly LpMove[] }>()
</script>

<template>
  <div v-if="moves.length > 0" class="flex flex-col gap-1.5" data-testid="lp-moves">
    <span class="text-[11px] text-muted">Last {{ moves.length === 1 ? 'game' : `${moves.length} games` }}</span>
    <!-- Eight columns: the full strip holds on one line in the profile's narrow aside. -->
    <ol class="grid grid-cols-8 gap-1">
      <li
        v-for="move in moves"
        :key="move.gameId"
        class="rounded-md py-0.5 text-center text-[11px] font-semibold tabular-nums"
        :class="move.delta >= 0 ? 'bg-result-win/12 text-result-win' : 'bg-result-loss/12 text-result-loss'"
      >
        {{ formatSigned(move.delta) }}
      </li>
    </ol>
  </div>
</template>
