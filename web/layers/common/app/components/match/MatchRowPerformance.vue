<script setup lang="ts">
import type { MatchSummarySelfReadModel } from '#shared/contract/api'
import { ordinal } from '#common/utils/ordinal'

// Performance score of a match-history row, in the right-edge slot: a ring
// filled to the score (`ScoreRing`), around the figure, or around the MVP crown
// (`gold`) or the ACE rosette (`primary`) derived from it. Fixed width per tier
// so the columns line up down the list.
//
// What the score is opens in a `TapTooltip`: hover, focus or a tap, never a
// mouse alone. The trigger is one `<span>` whatever the game, per "a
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
</script>

<template>
  <div class="flex w-7 shrink-0 items-center justify-center @[39rem]:w-9">
    <TapTooltip>
      <!-- `data-tap-card`: a tap here opens the card, not the row under it
           (`MatchRow`'s click handler). -->
      <span
        class="touch-target flex flex-col items-center rounded-sm"
        :class="focusable ? 'focus-ring' : undefined"
        :tabindex="focusable ? 0 : undefined"
        :aria-label="label"
        data-testid="match-perf"
        data-tap-card
      >
        <ScoreRing :score="perfScore" class="size-7 @[39rem]:size-[34px]">
          <UIcon
            v-if="accolade"
            :name="self.isMvp ? 'i-lucide-crown' : 'i-lucide-award'"
            class="size-3.5 @[39rem]:size-4"
            :class="self.isMvp ? 'text-gold' : 'text-primary'"
          />
        </ScoreRing>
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
