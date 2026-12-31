<script setup lang="ts">
import { formatDuration } from '#common/utils/durations'
import type { GamePlayer, GameState, GameTeam } from '~/types/game'
import type { LoadingPlayer, LoadingStatus } from '~/types/loading'
import { gameRows } from '~/utils/game-board'
import { leftTeam } from '~/utils/item-value'

/**
 * The running game, read through its own API: the board the loading screen
 * opened with (`GameLanes`), its players now carrying their level, summoner
 * spells and death timer beside who they are. Items and K/D/A are the game's
 * own scoreboard's. The strip over it carries the map, the kills of each side
 * and the game clock.
 *
 * This is the frame the in-game panels land in: over the board, the
 * next item to complete when we are a player rather than spectating.
 */
const props = defineProps<{
  game: GameState
  /** When `game.gameTime` was read, on this page's clock. */
  syncedAt: number
  /** The loading screen's players (`useLoadingPlayers`); empty until the roster is read. */
  lines?: LoadingPlayer[]
  /** Where the loading screen stands: while it reads, a player with no line yet is still coming. */
  loadingStatus?: LoadingStatus
}>()

// ─── The clock ──────────────────────────────────────────────────────────────

/**
 * The game is read every couple of seconds and only a change is sent, so the
 * time it carries can be minutes old. The clock runs from it on the page's own
 * time, and every update or snapshot sets it right again.
 */
const now = ref(Date.now())
let ticking: ReturnType<typeof setInterval> | undefined
onMounted(() => {
  ticking = setInterval(() => (now.value = Date.now()), 1000)
})
onBeforeUnmount(() => clearInterval(ticking))

const clock = computed(() => props.game.gameTime + Math.max(0, now.value - props.syncedAt) / 1000)

const MAPS: Record<number, string> = { 11: 'Summoner\'s Rift', 12: 'Howling Abyss', 30: 'Arena' }
const mapName = computed(() => MAPS[props.game.mapNumber] ?? 'Live game')

// ─── The board ──────────────────────────────────────────────────────────────

/** Ours on the left. Spectating, blue side is. */
const left = computed<GameTeam>(() => leftTeam(props.game))
const right = computed<GameTeam>(() => (left.value === 'ORDER' ? 'CHAOS' : 'ORDER'))

const { idOfAlias } = useChampionStatics()
const rows = computed(() => gameRows(props.game, props.lines ?? [], idOfAlias))

const kills = (team: GameTeam) => props.game.players.filter(player => player.team === team).reduce((sum, player: GamePlayer) => sum + player.kills, 0)

const sideLabel = (team: GameTeam, ours: boolean) => {
  if (props.game.myTeam) return ours ? 'Your team' : 'Enemy team'
  return team === 'ORDER' ? 'Blue side' : 'Red side'
}
</script>

<template>
  <div class="flex h-full flex-col gap-3 overflow-y-auto px-4 pb-4 pt-3">
    <header class="grid grid-cols-[1fr_auto_1fr] items-center gap-4">
      <div class="flex items-center gap-2.5">
        <span class="relative flex size-2.5 items-center justify-center">
          <span class="absolute inline-flex size-full animate-tm-pulse rounded-full bg-primary" />
          <span class="relative inline-flex size-1.5 rounded-full bg-primary" />
        </span>
        <span class="stat-label">{{ mapName }}</span>
      </div>

      <div class="flex items-baseline gap-3" :title="`Kills: ${sideLabel(left, true).toLowerCase()} ${kills(left)}, ${sideLabel(right, false).toLowerCase()} ${kills(right)}`">
        <span class="stat-value text-2xl leading-none text-ally">{{ kills(left) }}</span>
        <UIcon name="i-lucide-swords" class="size-4 self-center text-dimmed" />
        <span class="stat-value text-2xl leading-none text-enemy">{{ kills(right) }}</span>
      </div>

      <div class="flex items-center gap-3 justify-self-end">
        <span class="stat-value text-xl leading-none tabular-nums" title="Game time">{{ formatDuration(clock) }}</span>
        <slot name="actions" />
      </div>
    </header>

    <GameNextItem v-if="game.myTeam" :game="game" />

    <GameLanes
      :rows="rows"
      :lines="lines ?? []"
      :sides="{ ally: sideLabel(left, true), enemy: sideLabel(right, false) }"
      :reading="loadingStatus === 'reading'"
      :clock="clock"
    />
  </div>
</template>
