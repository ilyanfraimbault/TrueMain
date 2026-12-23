<script setup lang="ts">
import type { ChampionPosition } from '#shared/utils/positions'
import type { ChampionStaticListItem } from '#shared/types/static-data'

// Position + elo + patch + matchup pickers for the champion page, laid out as
// one row. The elo-rank select sits between the position picker and the patch
// select. It's optional: the per-player champion page has no rank scoping, so it
// omits the `selectedEloBracket` prop and the select simply isn't rendered — and
// the same goes for the matchup picker, which needs a champion list to search.
// `withDefaults` with an explicit `undefined`, not a bare `defineProps`: Vue
// casts an *absent* Boolean prop to `false` rather than leaving it undefined, so
// `truemainsOnly?: boolean` alone would make `truemainsOnly !== undefined`
// always true and render the population toggle on the player-scoped champion
// page — which passes no such prop, and where the question has no meaning. The
// other optional props default to `undefined` as well, which changes nothing for
// them: only Boolean props are cast.
//
// On a phone the global page's row would stack four lines of controls before
// the champion's name: there the lanes and the rank stay in view and
// the population, patch and opponent move into a "Filters" drawer. The player
// page has only the patch beside its lanes, so it keeps the row as is.
const props = withDefaults(defineProps<{
  selectedPatch: string
  selectedPosition: ChampionPosition | null
  patchOptions: Array<{ label: string, value: string }>
  selectedEloBracket?: string
  /**
   * Opponents offered by the matchup picker. Omit to hide it. The page
   * excludes the champion itself — a champion has no matchup against itself.
   */
  opponentOptions?: ChampionStaticListItem[]
  selectedOpponentId?: number | null
  /**
   * Population toggle. Optional like the rank select, and for the same
   * reason: the per-player champion page is already scoped to one account, so
   * "truemains or everyone" is not a question it can ask.
   */
  truemainsOnly?: boolean
  /**
   * Offer the picker's "All positions" button, emitted as `null`. Only the
   * player-scoped page sums a champion across positions; the global page's
   * aggregates answer for one position, so it keeps the button hidden.
   */
  allPositions?: boolean
}>(), { truemainsOnly: undefined, allPositions: false, selectedEloBracket: undefined, opponentOptions: undefined, selectedOpponentId: undefined })

const emit = defineEmits<{
  'update:patch': [value: string]
  'update:position': [value: ChampionPosition | null]
  'update:eloBracket': [value: string]
  'update:truemainsOnly': [value: boolean]
  'update:opponentChampionId': [value: number | null]
}>()

const collapsible = computed(() => props.opponentOptions !== undefined || props.truemainsOnly !== undefined)
const drawerOpen = ref(false)

// A pinned opponent rescopes every section below, so the drawer's trigger
// names it rather than hiding it behind a generic label.
const triggerLabel = computed(() => {
  const opponent = props.selectedOpponentId
    ? props.opponentOptions?.find(champion => champion.championId === props.selectedOpponentId)
    : undefined
  return opponent ? `Filters · vs ${opponent.name}` : 'Filters'
})
</script>

<template>
  <div
    class="flex flex-wrap items-center gap-2"
    :class="{ 'max-sm:w-full': collapsible }"
  >
    <RolePicker
      :fill="collapsible"
      :position="selectedPosition"
      :hide-all="!allPositions"
      @update:position="value => emit('update:position', value)"
    />
    <ChampionEloFilter
      v-if="selectedEloBracket !== undefined"
      class="max-sm:min-w-0 max-sm:flex-1"
      :model-value="selectedEloBracket"
      @update:model-value="value => emit('update:eloBracket', value)"
    />
    <div :class="collapsible ? 'hidden sm:contents' : 'contents'">
      <ChampionFiltersSecondary
        :selected-patch="selectedPatch"
        :patch-options="patchOptions"
        :opponent-options="opponentOptions"
        :selected-opponent-id="selectedOpponentId"
        :truemains-only="truemainsOnly"
        @update:patch="value => emit('update:patch', value)"
        @update:truemains-only="value => emit('update:truemainsOnly', value)"
        @update:opponent-champion-id="value => emit('update:opponentChampionId', value)"
      />
    </div>
    <UDrawer
      v-if="collapsible"
      v-model:open="drawerOpen"
      title="Filters"
      description="Which games the page is folded from."
    >
      <UButton
        icon="i-lucide-sliders-horizontal"
        :label="triggerLabel"
        color="neutral"
        variant="outline"
        class="sm:hidden"
      />
      <template #body>
        <ChampionFiltersSecondary
          stacked
          :selected-patch="selectedPatch"
          :patch-options="patchOptions"
          :opponent-options="opponentOptions"
          :selected-opponent-id="selectedOpponentId"
          :truemains-only="truemainsOnly"
          @update:patch="value => emit('update:patch', value)"
          @update:truemains-only="value => emit('update:truemainsOnly', value)"
          @update:opponent-champion-id="value => emit('update:opponentChampionId', value)"
        />
      </template>
    </UDrawer>
  </div>
</template>
