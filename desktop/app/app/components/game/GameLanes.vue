<script setup lang="ts">
import type { LoadingPlayer } from '~/types/loading'
import type { BoardRow } from '~/utils/game-board'
import { shownRow } from '~/utils/game-board'

/**
 * The board and, under it, one lane's matchup: ours, or the row being pointed
 * at for as long as it is. Shared by the loading screen and the running game,
 * so the page keeps its shape when the game starts.
 */
const props = withDefaults(defineProps<{
  rows: BoardRow[]
  /** The loading screen's players, which the lanes' edges are read from. */
  lines: LoadingPlayer[]
  sides?: { ally: string, enemy: string }
  reading?: boolean
  clock?: number | null
}>(), { sides: () => ({ ally: 'Your team', enemy: 'Enemy team' }), reading: false, clock: null })

const edges = useLaneEdges(() => props.lines)
const pointed = ref<string | null>(null)
const shown = computed(() => shownRow(props.rows, pointed.value))
</script>

<template>
  <div class="flex flex-col gap-3">
    <GameBoard v-model:pointed="pointed" :rows="rows" :edges="edges" :sides="sides" :reading="reading" :clock="clock" />
    <GameMatchup v-if="shown" :row="shown" :edge="edges.get(shown.lane) ?? null" />
  </div>
</template>
