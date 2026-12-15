<script setup lang="ts">
import type { GameState } from '~/types/game'
import { winProbability } from '~/utils/item-value'

/**
 * Each side's chance to win, on screen for the whole game: a model fitted on
 * our ranked games (`winProbability`) over each lane's creep-score, level and
 * kill lead, plus the map — turrets, inhibitors down, drakes, the Baron's and
 * the Elder's buffs, drawn by the shared `OverlayWinProbabilityBar`.
 */
const props = defineProps<{ game: GameState, syncedAt: number }>()

// The game is read every couple of seconds and only a change is sent: an
// inhibitor standing again or a buff running out is a matter of the clock,
// which runs here between two readings.
const now = ref(Date.now())
let ticking: ReturnType<typeof setInterval> | undefined
onMounted(() => {
  ticking = setInterval(() => (now.value = Date.now()), 1000)
})
onBeforeUnmount(() => clearInterval(ticking))
const clock = computed(() => props.game.gameTime + Math.max(0, now.value - props.syncedAt) / 1000)

const ours = computed(() => Math.round(winProbability(props.game, clock.value) * 100))
</script>

<template>
  <OverlayWinProbabilityBar :ours="ours" />
</template>
