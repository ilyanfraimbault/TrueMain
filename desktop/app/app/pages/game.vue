<script setup lang="ts">
import { OVERLAY_PANEL_INFO, OVERLAY_PANELS, PANEL_KEY } from '~/types/overlay'

/**
 * The running game. The gameflow phase opens this page on its own when a game
 * starts (`app.vue`), and the shell reads the game through its own API while
 * it runs (`useLiveGame`). Outside a game the page waits for the next one.
 *
 * In development a game can be played from a recorded tape without League —
 * `/dev/game-sim`, or `TRUEMAIN_LCU_REPLAY` (desktop/README.md).
 *
 * The in-game overlay is set up on its own page (`/overlay`), linked from
 * here: the page that shows the same panels in this window.
 */
const { state, screen } = useLcuState()
const { game, syncedAt } = useLiveGame()
const { view: loading } = useLoadingPlayers()
/** Which players are true mains of their champion, for the board. */
useTruemainMarks(loading)
const { view: overlay } = useGameOverlay()

const overlayStatus = computed(() => {
  const view = overlay.value
  if (!view) return null
  if (!view.supported) return 'The in-game overlay works on macOS and Windows.'
  if (!view.settings.enabled) return 'The in-game overlay is off.'
  // Each panel on a chord, as the player brings it up.
  const keys = OVERLAY_PANELS.flatMap((panel) => {
    const panelSettings = view.settings[PANEL_KEY[panel]]
    const chord = view.chords[panel]
    if (!panelSettings.enabled || !chord || panelSettings.trigger.kind === 'always') return []
    const how = panelSettings.trigger.kind === 'toggle' ? 'toggles' : 'shows'
    return [`${chord.label} ${how} ${OVERLAY_PANEL_INFO[panel].label.toLowerCase()}`]
  })
  return `The overlay shows over your game${keys.length ? `; ${keys.join(', ')}` : ''}. ${view.shortcut} hides it.`
})

const waiting = computed(() => {
  if (screen.value === 'in-game') {
    if (loading.value.status === 'rosterFailed') {
      return {
        title: 'Loading into the game',
        body: 'The client did not list this game\'s players, so there is no board for it. The game page opens once the game has loaded.',
      }
    }
    return {
      title: 'Loading into the game',
      body: 'The board fills in as soon as the game has loaded.',
    }
  }
  return {
    title: 'Not in a game',
    body: state.value.connected
      ? 'This page opens on its own when your next game starts.'
      : 'Start League of Legends: this page follows you into your next game on its own.',
  }
})
</script>

<template>
  <div class="h-full">
    <GameScreen v-if="screen === 'in-game' && game" :game="game" :synced-at="syncedAt" :lines="loading.players" :loading-status="loading.status">
      <template #actions>
        <UButton icon="i-lucide-layers" color="neutral" variant="ghost" size="sm" to="/overlay" aria-label="Overlay settings" title="Overlay settings" />
      </template>
    </GameScreen>

    <GameLoading v-else-if="screen === 'in-game' && loading.players.length" :view="loading">
      <template #actions>
        <UTooltip v-if="overlayStatus" :text="overlayStatus" :ui="{ content: 'h-auto max-w-sm whitespace-normal py-1.5' }">
          <UButton icon="i-lucide-layers" color="neutral" variant="ghost" size="sm" to="/overlay" aria-label="Overlay settings" />
        </UTooltip>
      </template>
    </GameLoading>

    <div v-else class="relative flex h-full flex-col items-center justify-center gap-5 overflow-hidden px-8 text-center">
      <ChampionArt :alias="backdropAlias()" fade="vignette" position="60% 25%" class="opacity-40" />
      <span class="relative flex size-3 items-center justify-center">
        <span class="absolute inline-flex size-full animate-tm-pulse rounded-full bg-primary" />
        <span class="relative inline-flex size-1.5 rounded-full bg-primary" />
      </span>
      <div class="relative space-y-2">
        <h1 class="text-2xl font-semibold tracking-tight text-highlighted">{{ waiting.title }}</h1>
        <p class="max-w-sm text-sm text-muted">{{ waiting.body }}</p>
      </div>
      <div v-if="overlayStatus" class="relative mt-4 flex items-center gap-3 rounded-lg bg-elevated/60 py-1.5 pl-3 pr-1.5 ring-1 ring-default">
        <UIcon name="i-lucide-layers" class="size-4 text-primary" />
        <span class="text-xs text-muted">{{ overlayStatus }}</span>
        <UButton label="Customize" color="neutral" variant="ghost" size="xs" to="/overlay" />
      </div>
    </div>
  </div>
</template>
