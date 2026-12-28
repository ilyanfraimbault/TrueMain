<script setup lang="ts">
import { formatCount } from '#shared/utils/counts'
import { formatPointDelta } from '#shared/utils/deltas'
import { championDisplayName } from '#shared/utils/champion-name'
import type { ChampionStaticListItem } from '#shared/types/static-data'
import { formatPercentage } from '#shared/utils/percentages'
import { POSITION_BY_VALUE } from '#shared/utils/positions'

const props = withDefaults(defineProps<{
  champion: ChampionStaticListItem | null
  /** Fallback label when the static list has no entry for the id. */
  championId: number
  position: string
  games: number
  /**
   * Share of the champion's games this partner was on the team for. Optional so
   * the trio list, whose rows are a slice of one duo rather than of the champion,
   * can leave it out rather than quote a share of the wrong denominator.
   */
  playRate?: number
  winRate: number
  /** Observed minus expected win rate — the value the list is ranked by. */
  synergy: number
  /** Renders as a button that reports clicks, for the partner list. */
  selectable?: boolean
  selected?: boolean
}>(), { selectable: false, selected: false, playRate: undefined })

const emit = defineEmits<{ select: [] }>()

const positionOption = computed(() => POSITION_BY_VALUE.get(props.position) ?? null)

// The synergy is the headline number, so it carries the colour. Near-zero stays
// neutral on purpose: a pairing that lands where its parts predicted is neither
// good nor bad news, and painting ±0.3 points green would invent a signal.
const NEUTRAL_BAND = 0.01
const synergyClass = computed(() => {
  if (Math.abs(props.synergy) < NEUTRAL_BAND) return 'text-muted'
  return props.synergy > 0 ? 'text-highlighted' : 'text-dimmed'
})
const gamesTooltip = computed(() =>
  `${formatCount(props.games)} game(s) together — `
  + `${formatPercentage(props.playRate ?? 0)} of this champion's games`,
)
const synergyLabel = computed(() => formatPointDelta(props.synergy, { unit: false }))
</script>

<template>
  <component
    :is="selectable ? 'button' : 'div'"
    :type="selectable ? 'button' : undefined"
    :aria-pressed="selectable ? selected : undefined"
    class="flex w-full items-center gap-3 rounded-md px-1.5 py-0 text-left transition-colors"
    :class="[
      selectable ? 'surface-hover cursor-pointer' : 'hover:bg-elevated/40',
      selected ? 'bg-elevated/60 ring-1 ring-inset ring-primary/40' : '',
    ]"
    @click="selectable && emit('select')"
  >
    <SkeletonImage
      v-if="champion?.iconUrl"
      :src="champion.iconUrl"
      :alt="champion.name"
      width="32"
      height="32"
      loading="lazy"
      class="size-8 shrink-0 rounded"
    />
    <div v-else class="size-8 shrink-0 rounded bg-elevated" aria-hidden="true" />

    <SkeletonImage
      v-if="positionOption"
      :src="positionOption.iconUrl"
      :alt="positionOption.label"
      :width="16"
      :height="16"
      loading="lazy"
      class="size-4 shrink-0 opacity-70"
    />

    <span class="min-w-0 flex-1 truncate text-sm text-default">
      {{ championDisplayName(championId, champion) }}
    </span>

    <!-- Sample size and raw win rate stay visible next to the synergy: the
         ranking value is a difference, and a difference means nothing without
         the two numbers and the count it came from. How often the pairing
         actually happens rides in the tooltip — it is what the backend's floor
         is expressed in, and "58 games" alone doesn't say whether that is a
         teammate you see constantly or twice a month. -->
    <UTooltip v-if="playRate !== undefined" :text="gamesTooltip">
      <span class="shrink-0 text-xs tabular-nums text-muted">
        {{ formatCount(games) }} games
      </span>
    </UTooltip>
    <span v-else class="shrink-0 text-xs tabular-nums text-muted">
      {{ formatCount(games) }} games
    </span>
    <span class="w-12 shrink-0 text-right text-xs tabular-nums text-muted">
      {{ formatPercentage(winRate, 0) }}
    </span>
    <span
      class="w-14 shrink-0 text-right text-sm font-semibold tabular-nums"
      :class="synergyClass"
    >
      {{ synergyLabel }}
    </span>
  </component>
</template>
