<script setup lang="ts">
import type { MatchDetailParticipantReadModel } from '#shared/contract/api'
import { ordinal } from '#common/utils/ordinal'

// A scoreboard player's performance score and placement. The score,
// placement and accolades come from the API, or on the desktop app from its own
// port of the model for a game only the client has — nothing is
// computed here.
// MVP = crown (best of the winning side) in the brand's genuine-gold accent;
// ACE = rosette (best of the losing side) in the rose `primary`. A game never
// graded (placement 0) keeps the column, empty, rather than ranking ten
// players 0th.
const props = defineProps<{
  participant: MatchDetailParticipantReadModel
}>()

// Neutral like every figure: the better the game, the brighter the number. The
// accolade's icon carries the only colour.
const pillClass = computed(() => {
  const score = props.participant.performanceScore
  if (score >= 65) return 'bg-accented text-highlighted'
  if (score >= 50) return 'bg-elevated text-default'
  return 'bg-elevated text-dimmed'
})
</script>

<template>
  <div class="flex w-[3.25rem] shrink-0 flex-col items-end gap-0.5">
    <template v-if="participant.placement > 0">
      <UTooltip :text="`Performance score ${participant.performanceScore}/100`">
        <span
          class="inline-flex items-center gap-1 rounded px-1.5 py-0.5 text-2xs font-bold leading-none tabular-nums"
          :class="pillClass"
        >
          <UIcon
            v-if="participant.isMvp || participant.isAce"
            :name="participant.isMvp ? 'i-lucide-crown' : 'i-lucide-award'"
            class="size-3"
            :class="participant.isMvp ? 'text-gold' : 'text-primary'"
            :aria-label="participant.isMvp ? 'MVP' : 'ACE'"
          />
          {{ participant.performanceScore }}
        </span>
      </UTooltip>
      <span class="text-2xs leading-none text-muted tabular-nums">
        {{ ordinal(participant.placement) }}
      </span>
    </template>
  </div>
</template>
