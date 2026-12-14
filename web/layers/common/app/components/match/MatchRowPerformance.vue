<script setup lang="ts">
import type { MatchSummarySelfReadModel } from '#shared/contract/api'
import { ordinal } from '#common/utils/ordinal'

// Performance score of a match-history row, in the right-edge slot it
// shares with the MVP/ACE accolade derived from it: a crowned game shows the
// crown (`gold`) or the ACE rosette (`primary`, as in the scoreboard), any
// other game prints the graded score, under a "Perf" micro-label from the
// row's `@[39rem]` tier, the one where the Victory/Defeat label comes back
// (#2726). A narrower row keeps the bare number. Fixed width per tier so the
// columns line up down the list.
//
// What the score is opens in a `TapTooltip`: hover, focus or a tap, never a
// mouse alone (#2726). The trigger is one `<span>` whatever the game, per "a
// tooltip trigger keeps the same DOM element".
const props = withDefaults(defineProps<{
  self: MatchSummarySelfReadModel
  /**
   * A keyboard stop whose focus opens the explanation. Off when the row is
   * itself the control (the accordion's toggle): no second stop inside it.
   */
  focusable?: boolean
}>(), {
  focusable: false,
})

const perfScore = computed(() => props.self.performanceScore)

const accolade = computed(() => {
  if (props.self.isMvp) return 'MVP'
  if (props.self.isAce) return 'ACE'
  return null
})

const headline = computed(() => {
  const detail = `Performance ${perfScore.value}/100 · ${ordinal(props.self.placement)} of 10 in this game`
  return accolade.value ? `${accolade.value} · ${detail}` : detail
})

const label = computed(() => accolade.value
  ? `${accolade.value}, performance score ${perfScore.value} out of 100`
  : `Performance score ${perfScore.value} out of 100`)

// Graded on the same three-tone ramp as the KDA ratio (`MatchRowKda`), and on
// the same thresholds the model's own bands imply: 50 is "average on every
// available component", so a standout has to clear it comfortably.
const perfColor = computed(() => {
  if (perfScore.value >= 75) return 'text-gold'
  if (perfScore.value >= 60) return 'text-data-good'
  return 'text-muted'
})

// A tap toggles the explanation; it must not also open or close the row's
// accordion under it. A mouse click still reaches the row.
let lastPointer = ''
function onPointerDown(event: PointerEvent) {
  lastPointer = event.pointerType
}
function onClick(event: MouseEvent) {
  if (lastPointer && lastPointer !== 'mouse') event.stopPropagation()
}
</script>

<template>
  <div class="flex w-7 shrink-0 items-center justify-center @[39rem]:w-9">
    <TapTooltip>
      <!-- The handlers only keep a tap from reaching the row: the hover card
           opens itself, on pointer, focus or tap. -->
      <!-- eslint-disable-next-line vuejs-accessibility/click-events-have-key-events, vuejs-accessibility/no-static-element-interactions -->
      <span
        class="touch-target flex flex-col items-center rounded-sm"
        :class="focusable ? 'focus-ring' : undefined"
        :tabindex="focusable ? 0 : undefined"
        :aria-label="label"
        data-testid="match-perf"
        @pointerdown="onPointerDown"
        @click="onClick"
      >
        <UIcon
          v-if="accolade"
          :name="self.isMvp ? 'i-lucide-crown' : 'i-lucide-award'"
          class="size-5 drop-shadow"
          :class="self.isMvp ? 'text-gold' : 'text-primary'"
          aria-hidden="true"
        />
        <template v-else>
          <span
            class="stat-label hidden @[39rem]:block"
            aria-hidden="true"
          >Perf</span>
          <span
            class="text-sm font-bold leading-tight tabular-nums"
            :class="perfColor"
            aria-hidden="true"
          >{{ perfScore }}</span>
        </template>
      </span>
      <template #content>
        <p class="font-semibold">
          {{ headline }}
        </p>
        <p class="mt-0.5 text-muted">
          How well this player played this game against the other nine, weighted by position.
          Not the Truemain score, which measures how much a champion is theirs.
        </p>
      </template>
    </TapTooltip>
  </div>
</template>
