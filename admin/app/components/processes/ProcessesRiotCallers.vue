<script setup lang="ts">
// Riot API tab: consumption by caller (#1035), a horizontal categorical bar chart of
// who is spending the budget.
import type { RiotApiCallerUsageReadModel } from '#site-shared/contract/api'

const props = defineProps<{
  callerBreakdown: RiotApiCallerUsageReadModel[]
  pending: boolean
}>()

const callerChartData = computed(() =>
  props.callerBreakdown.map(row => ({ label: row.caller, value: row.calls })),
)
</script>

<template>
  <UCard class="mb-6">
    <template #header>
      <PanelTitle variant="label" title="Consumption by caller" />
    </template>

    <ChartsRankedBarChart
      :rows="callerChartData"
      name="Calls"
      :label-width="120"
      :size="{ min: 120, step: 32 }"
      :loading="pending"
      empty-message="No calls recorded in this window."
    />
  </UCard>
</template>
