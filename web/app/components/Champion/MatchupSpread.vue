<script setup lang="ts">
import { useElementSize, useEventListener } from '@vueuse/core'
import type { ChampionStaticListItem } from '#shared/types/static-data'
import { ALL_POSITIONS, positionLabel, type PositionFilter } from '#shared/utils/positions'
import { isLoadingStatus } from '#common/utils/async-data'
import { championDisplayName } from '#shared/utils/champion-name'
import { RESULT_SPREAD_WASH } from '#common/utils/result-tone'
import { formatPercentage } from '#shared/utils/percentages'
import { rovingIndex } from '#common/utils/roving-index'
import {
  beeswarmRows,
  buildMatchupSpread,
  matchupSpreadMetrics,
  matchupSpreadPosition,
  type MatchupSpreadPoint,
} from '#shared/utils/matchup-spread'

// Every lane opponent on one axis, hardest left to easiest right. The
// axis is the lane win rate at 15 minutes — ahead in gold over the opponent
// holding the same role — not the game win rate: the question this answers is
// "do I win the lane", which a game won by the jungler does not.
const props = defineProps<{
  championId: number
  /**
   * The page's lane, the only filter the panel takes: the opponent is whoever held
   * that role on the other team, and a lane picked here apart from the page's would
   * contradict the build beside it. `ALL` (player scope only) pairs each of the
   * player's games with the opponent of the position they held in it.
   */
  position: PositionFilter | null
  champions: ChampionStaticListItem[]
  /** When set, the player's own games and their own lanes (the player champion page). */
  nameTag?: string
  eloBracket?: string
  patch?: string | null
}>()

const MIN_ROWS = 5

const { data, status, error } = useChampionMatchups(
  () => props.championId,
  () => props.position,
  { nameTag: () => props.nameTag, eloBracket: () => props.eloBracket, patch: () => props.patch },
)

// `idle` counts as loading: the fetch is client-only, and the server must not
// render a "no matchups" claim for a crawler to index.
const isLoading = computed(() => isLoadingStatus(status.value) && !data.value)

const championById = useChampionsById(() => props.champions)
const isAllPositions = computed(() => props.position === ALL_POSITIONS)
const emptyDescription = computed(() => {
  if (isAllPositions.value) return 'Not enough games against any opponent yet.'
  const roleName = positionLabel(props.position)?.toLowerCase()
  return roleName
    ? `Not enough games against any ${roleName} opponent yet.`
    : 'Not enough games against any opponent yet.'
})

const spread = computed(() => buildMatchupSpread(data.value?.matchups ?? []))
const hasPoints = computed(() => spread.value.points.length > 0)

const strip = ref<HTMLElement | null>(null)
const { width } = useElementSize(strip)

// Icons are positioned over the strip minus one icon, so the outermost ones
// stay inside it; the beeswarm gap is one icon plus a hair in that same unit.
// A narrow strip draws smaller icons on shorter rows (`matchupSpreadMetrics`).
const layout = computed(() => {
  const { icon, gap, row } = matchupSpreadMetrics(width.value)
  const points = spread.value.points
  const span = Math.max(1, width.value - icon)
  const xs = points.map(p => matchupSpreadPosition(p.delta, spread.value.halfWidth))
  const rows = beeswarmRows(xs, (icon + gap) / span)
  const low = Math.min(-1, ...rows)
  const high = Math.max(1, ...rows)
  const rowCount = Math.max(MIN_ROWS, high - low + 1)
  const offset = Math.floor((rowCount - (high - low + 1)) / 2)
  return {
    icon,
    height: rowCount * row,
    marks: points.map((point, i) => ({
      point,
      left: xs[i]! * span,
      top: (rows[i]! - low + offset) * row + (row - icon) / 2,
    })),
  }
})

function opponentName(point: MatchupSpreadPoint): string {
  const id = point.entry.opponentChampionId
  return championDisplayName(id, championById.value.get(id) ?? null)
}

// The tooltip sits on the opponent's own icon, so it states only the rate. It is
// the lane win rate at 15 min, never the game win rate the rest of the site calls
// "WR", so it says so, and spells out the minute rather than an "@15" shorthand.
// One player's games are a handful per opponent, so theirs also states the
// sample; the aggregate needs no such caveat.
function rateLabel(point: MatchupSpreadPoint): string {
  const rate = `Lane WR ${formatPercentage(point.laneWinRate, 0)} (at 15 minutes)`
  if (!props.nameTag) return rate
  const games = point.entry.decidedLaneGames
  return `${rate} (${games} ${games === 1 ? 'game' : 'games'})`
}

// The icon is the only place the name shows, so the accessible name carries it.
function accessibleLabel(point: MatchupSpreadPoint): string {
  return `${opponentName(point)}: ${rateLabel(point)}`
}

// Same deep link as the matchup rows: the `/matchup` tool with both champions
// and the role pinned.
function matchupToolLink(opponentChampionId: number): string | undefined {
  if (!props.position || isAllPositions.value) return undefined
  const query = new URLSearchParams({
    champion: String(props.championId),
    position: props.position,
    opponent: String(opponentChampionId),
  })
  return `/matchup?${query.toString()}`
}

// A tooltip is hover-only, so a touch reader would never see a rate. On
// touch, the first tap on an icon selects it and the line under the strip reads its
// rate; a second tap on the same icon follows its link to the matchup.
// The strip catches the tap in its capture phase: the icon's own link handler would
// otherwise navigate before anything on the icon could cancel it. Keyboard and mouse
// readers are untouched — they reach the rate through the icon's tooltip.
const selectedId = ref<number | null>(null)
let lastPointerType = ''
watch(() => props.position, () => { selectedId.value = null })
const selected = computed(() =>
  layout.value.marks.find(mark => mark.point.entry.opponentChampionId === selectedId.value)?.point ?? null)

function notePointer(event: PointerEvent) {
  lastPointerType = event.pointerType
}

function onStripClick(event: MouseEvent) {
  if (lastPointerType !== 'touch') return
  const mark = (event.target as Element | null)?.closest<HTMLElement>('[data-opponent-id]')
  const id = Number(mark?.dataset.opponentId)
  if (!mark || selectedId.value === id) return
  event.preventDefault()
  event.stopPropagation()
  selectedId.value = id
}

useEventListener(strip, 'pointerdown', notePointer, { capture: true })
useEventListener(strip, 'click', onStripClick, { capture: true })

// One Tab stop for the whole band: some forty icons in a row would each take
// one before the synergies. A roving tabindex keeps the band as drawn — the
// arrows walk the opponents in axis order, hardest to easiest, Home and End
// jump to the ends — and Tab leaves it at once. The stop stays on the last icon
// visited, and goes back to the first when the opponents change.
const focusIndex = ref(0)
watch(() => spread.value.points, () => { focusIndex.value = 0 })

function onStripKeydown(event: KeyboardEvent) {
  const modified = event.altKey || event.ctrlKey || event.metaKey || event.shiftKey
  const next = rovingIndex(focusIndex.value, event.key, layout.value.marks.length, modified)
  if (next === null) return
  event.preventDefault()
  focusIndex.value = next
  strip.value?.querySelectorAll<HTMLElement>('[data-opponent-id]')[next]?.focus()
}
useEventListener(strip, 'keydown', onStripKeydown)

const NuxtLinkComponent = resolveComponent('NuxtLink')
</script>

<template>
  <SectionCard :level="2" title="Matchups">

    <USkeleton v-if="isLoading" class="h-40 w-full rounded-md" />

    <FetchErrorAlert v-else-if="error" :error="error" title="Failed to load the matchups" />

    <UEmpty
      v-else-if="!hasPoints"
      size="sm"
      icon="i-lucide-swords"
      :description="emptyDescription"
    />

    <div
      v-else
      ref="strip"
      class="relative overflow-hidden rounded-md"
      :class="RESULT_SPREAD_WASH"
      :style="{ height: `${layout.height}px` }"
    >
      <div class="absolute inset-y-2 left-1/2 w-px bg-accented" aria-hidden="true" />
      <UTooltip
        v-for="(mark, index) in layout.marks"
        :key="mark.point.entry.opponentChampionId"
        :text="rateLabel(mark.point)"
      >
        <component
          :is="matchupToolLink(mark.point.entry.opponentChampionId) ? NuxtLinkComponent : 'div'"
          :to="matchupToolLink(mark.point.entry.opponentChampionId)"
          :role="matchupToolLink(mark.point.entry.opponentChampionId) ? undefined : 'img'"
          :aria-label="accessibleLabel(mark.point)"
          :tabindex="index === focusIndex ? 0 : -1"
          :data-opponent-id="mark.point.entry.opponentChampionId"
          class="focus-ring absolute rounded"
          :class="{ 'outline-2 outline-offset-2 outline-primary': selectedId === mark.point.entry.opponentChampionId }"
          :style="{ left: `${mark.left}px`, top: `${mark.top}px`, width: `${layout.icon}px`, height: `${layout.icon}px` }"
          @focus="focusIndex = index"
        >
          <SkeletonImage
            v-if="championById.get(mark.point.entry.opponentChampionId)?.iconUrl"
            :src="championById.get(mark.point.entry.opponentChampionId)!.iconUrl"
            :alt="opponentName(mark.point)"
            :width="layout.icon"
            :height="layout.icon"
            loading="lazy"
            class="size-full rounded"
          />
          <div v-else class="size-full rounded bg-elevated" />
        </component>
      </UTooltip>
    </div>

    <p v-if="hasPoints && selected" class="mt-2 text-sm text-muted" aria-live="polite">
      {{ rateLabel(selected) }}
    </p>
  </SectionCard>
</template>
