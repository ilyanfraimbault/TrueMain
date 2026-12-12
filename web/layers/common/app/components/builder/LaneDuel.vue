<script setup lang="ts">
import type { CompositionLaneReadModel } from '#shared/contract/api'
import { formatPercentage } from '#shared/utils/percentages'
import type { ChampionPosition } from '#shared/utils/positions'
import { winRateTone } from '#common/utils/rate-tone'

/**
 * Between the two teams, as the desktop app's champion select draws it
 * (`DraftLaneDuel`): the role, then how that lane goes — over the same games
 * the build below is computed from (#1117), so it never describes another
 * sample.
 *
 * The role strip is the one control here: it gates every fetch on the page and
 * decides which two cards on the board are the matchup. The champions
 * themselves are picked on their cards, never repeated here.
 */
const props = defineProps<{
  position: ChampionPosition | null
  hasChampion: boolean
  hasOpponent: boolean
  /** The lane read over the recommendation's sample; null until it resolves. */
  lane: CompositionLaneReadModel | null
  loading: boolean
  /**
   * The recommendation request failed: the page's alert says so and offers the
   * retry, so the centre keeps the dash and drops "nothing decided yet", which
   * would read as a measured result (#2723).
   */
  failed?: boolean
}>()

defineEmits<{
  'update:position': [value: ChampionPosition | null]
}>()

// The jungle has no lane (#939): the same figures are read as a matchup tempo.
const laneNoun = computed<'lane' | 'matchup'>(() => (props.position === 'JUNGLE' ? 'matchup' : 'lane'))

/** The figures are read once all three picks are in; before that the centre says what is missing. */
const missing = computed(() => {
  if (!props.position) return 'Choose your role'
  if (!props.hasChampion) return 'Pick your champion'
  if (!props.hasOpponent) return 'Pick the role opponent'
  return null
})
</script>

<template>
  <div class="flex flex-col items-center gap-5 text-center">
    <RolePicker
      :position="position"
      hide-all
      @update:position="$emit('update:position', $event)"
    />

    <div class="flex min-h-20 flex-col items-center justify-center gap-1.5">
      <p
        v-if="missing"
        class="text-sm text-muted"
      >
        {{ missing }}
      </p>
      <template v-else-if="loading">
        <USkeleton class="h-8 w-16" />
        <USkeleton class="h-2.5 w-20" />
      </template>
      <template v-else-if="lane?.winRate != null">
        <span
          class="text-4xl font-semibold leading-none tabular-nums"
          :class="winRateTone(lane.winRate)"
        >{{ formatPercentage(lane.winRate, 0) }}</span>
        <span class="stat-label">{{ laneNoun === 'matchup' ? 'Ahead at 15' : 'Lane win rate' }}</span>
        <BuilderMatchupLaneGaps
          class="mt-1"
          :lane="lane"
          :lane-noun="laneNoun"
        />
      </template>
      <template v-else>
        <span class="text-4xl font-semibold leading-none text-dimmed">—</span>
        <span class="stat-label">{{ laneNoun === 'matchup' ? 'Ahead at 15' : 'Lane win rate' }}</span>
        <span
          v-if="!failed"
          class="text-xs text-muted"
        >nothing decided yet</span>
      </template>
    </div>
  </div>
</template>
