<script setup lang="ts">
// Database panel: the largest tables by total size, from the page's
// `GET /api/ops/db/tables` payload (both engines, #1023).
import type { TableStatRow } from '#site-shared/contract/api'
import { humanizeBytes } from '~~/shared/utils/format'

const props = defineProps<{
  tables: TableStatRow[] | null | undefined
  pending: boolean
}>()

// A ranked chart: table names are long snake_case strings that collide badly on a
// vertical x-axis, so they go on the left axis where full names fit.
const TOP_N = 12
const topTables = computed(() =>
  [...(props.tables ?? [])]
    .sort((a, b) => b.totalBytes - a.totalBytes)
    .slice(0, TOP_N)
    // The label carries the engine: a name can exist on both sides, and a
    // bar chart has no other column to tell them apart.
    .map(t => ({ label: `${t.tableName} (${storageEngineLabel(t.engine)})`, value: t.totalBytes })),
)
// The value axis and the tooltip value, in humanized bytes.
const sizeValueFormatter = (tick: number | Date) => humanizeBytes(Number(tick), 0)
</script>

<template>
  <UCard class="mb-6" :ui="{ root: 'overflow-visible' }">
    <template #header>
      <PanelTitle variant="label" :title="`Top ${TOP_N} tables by total size`" />
    </template>
    <ChartsRankedBarChart
      :rows="topTables"
      name="Total size"
      :label-width="180"
      :size="{ min: 260, step: 28 }"
      :value-formatter="sizeValueFormatter"
      :loading="pending"
      empty-message="No tables reported."
    />
  </UCard>
</template>
