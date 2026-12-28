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
defineProps<{
  participant: MatchDetailParticipantReadModel
}>()
</script>

<template>
  <div class="flex w-[3.25rem] shrink-0 items-center justify-end gap-1.5">
    <template v-if="participant.placement > 0">
      <span class="flex flex-col items-center gap-0.5">
        <UIcon
          v-if="participant.isMvp || participant.isAce"
          :name="participant.isMvp ? 'i-lucide-crown' : 'i-lucide-award'"
          class="size-3"
          :class="participant.isMvp ? 'text-gold' : 'text-primary'"
          :aria-label="participant.isMvp ? 'MVP' : 'ACE'"
        />
        <span class="text-2xs leading-none text-muted tabular-nums">{{ ordinal(participant.placement) }}</span>
      </span>
      <UTooltip :text="`Performance score ${participant.performanceScore}/100`">
        <span class="relative inline-flex">
          <span class="sr-only">Performance score {{ participant.performanceScore }} out of 100</span>
          <ScoreRing :score="participant.performanceScore" class="size-[30px]" />
        </span>
      </UTooltip>
    </template>
  </div>
</template>
