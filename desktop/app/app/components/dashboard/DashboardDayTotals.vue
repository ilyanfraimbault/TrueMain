<!--
  The player's day in figures, on the day's own heading in the match history:
  its record, the time played and its net LP on Solo/Duo. The LP is the sum of
  the gains the local history measured; a day with Solo/Duo games it could not
  measure says so beside the figure.
-->
<script setup lang="ts">
import type { DaySummary } from '~/utils/today'
import { formatPlayTime, partialLpNote } from '~/utils/today'

const props = defineProps<{ summary: DaySummary }>()

const partial = computed(() => partialLpNote(props.summary))
</script>

<template>
  <p class="flex items-center gap-3 tabular-nums text-muted">
    <span class="font-semibold text-highlighted">{{ summary.wins }}W – {{ summary.losses }}L</span>
    <span>{{ formatPlayTime(summary.seconds) }}</span>
    <span
      v-if="summary.lp !== null"
      class="flex items-center gap-1 font-semibold text-default"
      :aria-label="`${summary.lp >= 0 ? 'Gained' : 'Lost'} ${Math.abs(summary.lp)} LP today`"
    >
      <UIcon
        :name="summary.lp >= 0 ? 'i-lucide-trending-up' : 'i-lucide-trending-down'"
        class="size-3.5 shrink-0"
        :class="summary.lp >= 0 ? 'text-result-win' : 'text-result-loss'"
      />
      {{ Math.abs(summary.lp) }} LP
      <WarningDot v-if="partial" :text="partial" />
    </span>
  </p>
</template>
