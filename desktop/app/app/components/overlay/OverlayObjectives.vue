<script setup lang="ts">
import type { DrakeElement, GameState, NeutralTimers } from '~/types/game'
import type { ObjectiveKey, PillStatus } from '~/utils/objective-timers'
import { SOON_SECONDS, dragonLabel, drakeIcon, formatCountdown, objectiveIcon, pillStatus } from '~/utils/objective-timers'

/**
 * The neutral objectives' next spawns — a pill each for the dragon pit, the
 * Voidgrubs, the Rift Herald and Baron, in the shared `OverlayObjectivesStrip` —
 * counted down here from the shell's timers. A pill that does not matter yet
 * (the Herald before the grubs are gone, Baron before the Herald is) waits in
 * grey; a camp that will not come again leaves the strip. The pit's next drake
 * — its element once the Rift turned to it, the Elder once a side holds the
 * soul — shows between the sides once a drake fell.
 *
 * Only what the game shows every player: the shell derives the times from
 * the season's spawn rules and the kills the event feed announces
 * (`crates/live-client/src/timers.rs`). Off Summoner's Rift's standard rules
 * (ARAM, Swiftplay…) there are none, and the shell keeps the panel off.
 */
const props = defineProps<{ game: GameState, syncedAt: number }>()

// The shell sends game times; the clock runs here between two readings.
const now = ref(Date.now())
let ticking: ReturnType<typeof setInterval> | undefined
onMounted(() => {
  ticking = setInterval(() => (now.value = Date.now()), 1000)
})
onBeforeUnmount(() => clearInterval(ticking))
const clock = computed(() => props.game.gameTime + Math.max(0, now.value - props.syncedAt) / 1000)

const timers = computed<NeutralTimers | null>(() => props.game.objectives.timers)
const blue = computed(() => props.game.objectives.order.drakes)
const red = computed(() => props.game.objectives.chaos.drakes)
/** The pit's next drake shows between the sides once there is a race: a drake fell. */
const racing = computed(() => blue.value.length + red.value.length > 0)

const NAMES: Record<Exclude<ObjectiveKey, 'dragon'>, string> = { grubs: 'Voidgrubs', herald: 'Rift Herald', baron: 'Baron Nashor' }

const soon = (status: PillStatus) => status.kind === 'countdown' && status.seconds <= SOON_SECONDS

const pills = computed(() => {
  const all = timers.value
  if (!all) return []
  return (['dragon', 'grubs', 'herald', 'baron'] as const)
    .map(key => ({ key, status: pillStatus(key, all, clock.value) }))
    .flatMap(({ key, status }) => (status.kind === 'done'
      ? []
      : [{
          key,
          name: key === 'dragon' ? dragonLabel(all) : NAMES[key],
          icon: objectiveIcon(key, all),
          state: status.kind,
          countdown: status.kind === 'up' ? null : formatCountdown(status.seconds),
          soon: soon(status),
        }]))
})

const drakes = (elements: DrakeElement[]) => elements.map(element => ({ element, icon: drakeIcon(element) }))
const next = computed(() => (timers.value && racing.value ? { icon: objectiveIcon('dragon', timers.value), label: dragonLabel(timers.value) } : null))
</script>

<template>
  <OverlayObjectivesStrip v-if="timers" :pills="pills" :blue="drakes(blue)" :red="drakes(red)" :next="next" />
</template>
