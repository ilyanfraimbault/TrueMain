<script setup lang="ts">
// Overview card: main candidates by status, from the `candidatesByStatus` block of
// `GET /api/ops/stats/overview` (fetched by the page).
import type { OverviewReadModel } from '#site-shared/contract/api'
import { formatNumber } from '~~/shared/utils/format'

const props = defineProps<{
  stats: OverviewReadModel | null | undefined
  pending: boolean
}>()

// Candidate pipeline buckets as ordered (label, count) pairs. The colors trace
// the New -> Validated flow using the semantic status vocabulary.
const candidateBuckets = computed(() => {
  const c = props.stats?.candidatesByStatus
  if (!c) {
    return []
  }
  return CANDIDATE_STATUSES.map(status => ({ label: status, count: c[status], color: candidateStatusMeta(status).color }))
})

const candidatesTotal = computed(() =>
  candidateBuckets.value.reduce((sum, b) => sum + (b.count ?? 0), 0),
)

// The candidate pipeline as a ranked bar chart, one rosegold series in flow order.
const candidateChartData = computed(() =>
  candidateBuckets.value.map(b => ({ label: b.label, value: b.count ?? 0 })),
)
</script>

<template>
  <UCard :ui="{ root: 'overflow-visible' }">
    <template #header>
      <div class="flex items-center justify-between">
        <PanelTitle
          variant="label"
          title="Candidate pipeline"
          subtitle="Main candidates by status."
        />
        <UBadge
          v-if="!pending"
          color="neutral"
          variant="subtle"
          :label="`${formatNumber(candidatesTotal)} total`"
        />
      </div>
    </template>

    <USkeleton v-if="pending" class="h-[220px] w-full" />
    <div
      v-else-if="candidatesTotal === 0"
      class="h-[220px] flex items-center justify-center text-sm text-muted"
    >
      No candidates yet.
    </div>
    <div v-else class="space-y-4">
      <div class="flex flex-wrap gap-2">
        <UBadge
          v-for="bucket in candidateBuckets"
          :key="bucket.label"
          :color="bucket.color"
          variant="subtle"
        >
          {{ bucket.label }}: {{ formatNumber(bucket.count) }}
        </UBadge>
      </div>
      <ChartsRankedBarChart
        :rows="candidateChartData"
        name="Candidates"
        :label-width="96"
        :size="{ min: 200, step: 34 }"
      />
    </div>
  </UCard>
</template>
