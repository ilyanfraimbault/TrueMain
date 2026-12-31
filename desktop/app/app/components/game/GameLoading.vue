<script setup lang="ts">
import type { LoadingView } from '~/types/loading'
import { loadingRows } from '~/utils/game-board'

/**
 * The game while it loads: the board the running game keeps, on what the
 * loading screen has read so far through the player's own client.
 */
const props = defineProps<{ view: LoadingView }>()

const rows = computed(() => loadingRows(props.view.players))
const reading = computed(() => props.view.status === 'reading')

/** Players whose games are still being read. */
const left = computed(() => (reading.value
  ? props.view.players.filter(player => player.kind === 'known' && player.form.state === 'pending').length
  : 0))
</script>

<template>
  <div class="flex h-full flex-col gap-3 overflow-y-auto px-4 pb-4 pt-3">
    <header class="flex h-8 shrink-0 items-center gap-3">
      <h1 class="text-lg font-semibold tracking-tight text-highlighted">Loading into the game</h1>
      <span v-if="left" class="ml-auto text-xs tabular-nums text-muted" role="status">Reading {{ left }} more {{ left === 1 ? 'player' : 'players' }}</span>
      <div :class="!left && 'ml-auto'"><slot name="actions" /></div>
    </header>
    <GameLanes :rows="rows" :lines="view.players" :reading="reading" />
  </div>
</template>
