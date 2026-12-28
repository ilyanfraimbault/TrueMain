<script setup lang="ts">
import type { MatchSummarySelfReadModel } from '#shared/contract/api'
import { formatKda, kdaRatio } from '#shared/utils/kda'

// K/D/A of a match row with the ratio under it. A fixed width, not a min-width:
// a 12/2/15 game and a 4/8/8 game must take the same box, or every column to
// their right drifts row to row.
const props = defineProps<{
  self: MatchSummarySelfReadModel
}>()

// A deathless game is Perfect, the top of the scale whatever its kills.
const ratio = computed(() => props.self.deaths === 0 ? Infinity : kdaRatio(props.self))
const ratioLabel = computed(() => formatKda(props.self))

// Three neutral steps: white for a standout (Perfect or 5+), default for a solid
// game (3+), muted otherwise. Gold is the MVP crown's alone.
const ratioColor = computed(() => {
  if (ratio.value >= 5) return 'text-highlighted'
  if (ratio.value >= 3) return 'text-default'
  return 'text-muted'
})
</script>

<template>
  <div class="w-[4.5rem] shrink-0 text-center leading-tight">
    <p class="flex items-baseline justify-center gap-0.5 text-sm font-semibold tabular-nums text-highlighted">
      {{ self.kills }}<span class="text-dimmed">/</span>{{ self.deaths }}<span class="text-dimmed">/</span>{{ self.assists }}
    </p>
    <p class="text-2xs font-medium tabular-nums" :class="ratioColor">{{ ratioLabel }}</p>
  </div>
</template>
