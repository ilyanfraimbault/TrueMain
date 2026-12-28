<script setup lang="ts">
import type { MatchDetailParticipantReadModel } from '#shared/contract/api'
import type { MatchDetailStat } from './MatchDetailStatGrid.vue'

// The selected player's lane at 15 minutes against the opposing position.
const props = defineProps<{
  participant: MatchDetailParticipantReadModel
}>()

// A laning differential is a measurement, so it stays neutral rather than
// taking the blue/red the row uses for *which side won*. Ahead is white, behind
// is dimmed — the same one-sided read as every other
// number on the site.
function diffTone(value: number) {
  if (value > 0) return 'text-highlighted'
  if (value < 0) return 'text-dimmed'
  return 'text-muted'
}
function diff(value: number, label: string): MatchDetailStat {
  return { value: value > 0 ? `+${value}` : `${value}`, label, tone: diffTone(value) }
}

const stats = computed<MatchDetailStat[] | null>(() => {
  const laning = props.participant.laning15
  if (!laning) return null
  // Winning the level-2 race is an advantage, not a victory: it reads
  // like the three diffs beside it, not in the result colours.
  const levelTwo = props.participant.firstToLevelTwo
  return [
    diff(laning.csDiff, 'CS diff'),
    diff(laning.goldDiff, 'Gold diff'),
    diff(laning.xpDiff, 'XP diff'),
    {
      value: levelTwo === null ? '—' : levelTwo ? 'Yes' : 'No',
      label: 'First level 2',
      tone: levelTwo ? 'text-highlighted' : 'text-muted',
    },
  ]
})
</script>

<template>
  <MatchDetailCard title="Laning phase (at 15)" icon="i-lucide-swords">
    <MatchDetailStatGrid v-if="stats" :stats="stats" />
    <p v-else class="text-2xs text-muted">No laning data for this game.</p>
  </MatchDetailCard>
</template>
