<script setup lang="ts">
import type { ChampionStaticListItem } from '#shared/types/static-data'

// The champion page's secondary filters — population, patch, opponent — drawn
// twice by `ChampionFilters`: inline in its row from `sm` up, and stacked under
// labels in the phone's "Filters" drawer. Same props and events either
// way, so the two can never drift apart.
const props = withDefaults(defineProps<{
  selectedPatch: string
  patchOptions: Array<{ label: string, value: string }>
  opponentOptions?: ChampionStaticListItem[]
  selectedOpponentId?: number | null
  truemainsOnly?: boolean
  /** The drawer's layout: one labelled field per line, every control full width. */
  stacked?: boolean
}>(), { truemainsOnly: undefined, stacked: false, opponentOptions: undefined, selectedOpponentId: undefined })

const emit = defineEmits<{
  'update:patch': [value: string]
  'update:truemainsOnly': [value: boolean]
  'update:opponentChampionId': [value: number | null]
}>()

// Inline, a plain `contents` box: a `UFormField` without a label still draws
// an empty label row, which the flex row would space like a control.
const FormField = resolveComponent('UFormField')
const field = computed(() => props.stacked ? FormField : 'div')

// The toggle hides itself where the wider population is not aggregated
// (`populationToggle`); its drawer label has to go with it.
const populationShown = useRuntimeConfig().public.populationToggle === true

function onPatchChange(value: unknown) {
  if (typeof value !== 'string' || !value) return
  emit('update:patch', value)
}
</script>

<template>
  <div :class="stacked ? 'flex flex-col gap-4' : 'contents'">
    <!-- Beside the rank select because the two answer the same question — which
         games am I looking at — and a reader who narrows one usually wants the
         other in view. -->
    <component
      :is="field"
      v-if="truemainsOnly !== undefined && populationShown"
      :label="stacked ? 'Population' : undefined"
      :class="stacked ? '' : 'contents'"
    >
      <ChampionTruemainToggle
        :model-value="truemainsOnly"
        :disabled="Boolean(selectedOpponentId)"
        disabled-reason="Matchups are aggregated from truemains only, so this stays on while an opponent is pinned."
        @update:model-value="value => emit('update:truemainsOnly', value)"
      />
    </component>
    <component
      :is="field"
      :label="stacked ? 'Patch' : undefined"
      :class="stacked ? '' : 'contents'"
    >
      <USelect
        :model-value="selectedPatch"
        :items="patchOptions"
        placeholder="Patch"
        aria-label="Patch"
        :class="stacked ? 'w-full' : 'w-28'"
        @update:model-value="onPatchChange"
      />
    </component>
    <!-- The matchup sits with the other filters because it scopes the same
         sections they do: pick an opponent and every build below is recomputed
         from the games where the two actually met. -->
    <component
      :is="field"
      v-if="opponentOptions"
      :label="stacked ? 'Opponent' : undefined"
      :class="stacked ? '' : 'contents'"
    >
      <div class="flex items-center gap-1.5">
        <span v-if="!stacked" class="text-xs text-dimmed" aria-hidden="true">vs</span>
        <!-- The picker owns its own clear affordance; a second one beside it
             would be two crosses for one action. -->
        <ChampionPicker
          :champions="opponentOptions"
          :champion-id="selectedOpponentId ?? null"
          label="Opponent"
          placeholder="Any opponent"
          :trigger-class="stacked ? 'w-full' : 'w-44'"
          @update:champion-id="value => emit('update:opponentChampionId', value)"
        />
      </div>
    </component>
  </div>
</template>
