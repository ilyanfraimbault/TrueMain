<script setup lang="ts">
// Candidates card of the Accounts hub's Pipeline tab: the `main_candidates` rows,
// searchable by Riot ID / PUUID / champion id, filterable by status + region,
// server-paged. A row click asks the tab to open the candidate slide-over. Split
// out of `AccountsPipeline.vue` (#1436); exposes `refresh`/`pending` for the
// hub's navbar button.
import type { TableColumn } from '@nuxt/ui'
import type { CandidateRowReadModel, MainCandidateStatus } from '#site-shared/contract/api'
import { formatCappedCount, formatDateTime } from '~~/shared/utils/format'

defineEmits<{
  select: [id: string]
}>()

const { nameFor, iconFor } = useChampionStatic()

// Status badge colors/icons live in `utils/candidate-status.ts` (auto-imported)
// so this page and the account explorer badge a status identically.
const candidateStatusItems = [
  { label: 'All statuses', value: ALL },
  ...CANDIDATE_STATUSES.map(status => ({ label: status, value: status })),
]

const {
  filters,
  page,
  pageSize,
  hasActiveFilters,
  resetFilters,
  data,
  pending,
  error,
  refresh,
  total,
} = usePagedList({
  defaults: { status: ALL as 'all' | MainCandidateStatus, region: ALL as string, search: '' },
  pageSize: 25,
  fetch: query => useOps('/candidates', query),
})

const rows = computed<CandidateRowReadModel[]>(() => data.value?.candidates ?? [])
// A wide filter's total is counted up to a cap (#2304): the badge and the page
// count then read as lower bounds, and the pager stops at the capped page.
const totalCapped = computed(() => data.value?.totalCapped ?? false)

const candidateColumns: TableColumn<CandidateRowReadModel>[] = [
  { accessorKey: 'championId', header: 'Champion' },
  { accessorKey: 'riotId', header: 'Riot ID' },
  { accessorKey: 'platformId', header: 'Region' },
  { accessorKey: 'status', header: 'Status' },
  { accessorKey: 'score', header: 'Score' },
  { accessorKey: 'discoveredAtUtc', header: 'Discovered' },
  { accessorKey: 'validatedAtUtc', header: 'Validated' },
]

defineExpose({ refresh, pending })
</script>

<template>
  <UCard :ui="{ body: 'p-0 sm:p-0' }" class="mb-8">
    <template #header>
      <div class="flex flex-col gap-3">
        <div class="flex items-center justify-between gap-2">
          <PanelTitle
            title="Candidates"
            subtitle="Main-candidate ingestion pipeline · New → Scored → Queued → Processing → Validated."
          />
          <UBadge
            v-if="!pending"
            color="neutral"
            variant="subtle"
            :label="`${formatCappedCount(total, totalCapped)} total`"
          />
        </div>

        <!-- Candidate filters -->
        <div class="flex flex-wrap items-center gap-2">
          <UInput
            v-model="filters.search"
            aria-label="Search candidates"
            icon="i-lucide-search"
            placeholder="Riot ID, PUUID or champion id"
            class="w-full sm:w-80"
            :loading="pending"
          />
          <USelect
            v-model="filters.status"
            aria-label="Status"
            :items="candidateStatusItems"
            icon="i-lucide-filter"
            placeholder="Status"
            class="w-44"
          />
          <USelect
            v-model="filters.region"
            aria-label="Region"
            :items="REGION_ITEMS"
            icon="i-lucide-globe"
            placeholder="Region"
            class="w-40"
          />
          <UButton
            v-if="hasActiveFilters"
            icon="i-lucide-x"
            color="neutral"
            variant="ghost"
            label="Clear"
            @click="resetFilters"
          />
        </div>
      </div>
    </template>

    <FetchErrorAlert
      v-if="error"
      :error="error"
      title="Failed to load candidates"
      class="m-4"
    />

    <UTable
      :data="rows"
      :columns="candidateColumns"
      :loading="pending"
      loading-color="primary"
      :ui="{ tr: 'cursor-pointer hover:bg-elevated/40', td: 'py-2' }"
      @select="(_event, row) => $emit('select', row.original.id)"
    >
      <template #championId-cell="{ row }">
        <div class="flex items-center gap-2.5">
          <NuxtImg
            v-if="iconFor(row.original.championId)"
            :src="iconFor(row.original.championId)!"
            :alt="nameFor(row.original.championId)"
            width="28"
            height="28"
            loading="lazy"
            class="size-7 rounded-md ring-1 ring-default"
          />
          <div
            v-else
            class="size-7 rounded-md bg-elevated ring-1 ring-default"
          />
          <span class="font-medium text-highlighted">
            {{ nameFor(row.original.championId) }}
          </span>
        </div>
      </template>
      <template #riotId-cell="{ row }">
        <span
          class="text-sm"
          :class="row.original.gameName ? 'text-default' : 'text-dimmed italic'"
        >
          {{ candidateRiotIdLabel(row.original.gameName, row.original.tagLine) }}
        </span>
      </template>
      <template #platformId-cell="{ row }">
        <span class="font-mono text-xs text-muted">{{ row.original.platformId }}</span>
      </template>
      <template #status-cell="{ row }">
        <UBadge
          :color="candidateStatusColor(row.original.status)"
          variant="subtle"
          size="sm"
          :icon="candidateStatusIcon(row.original.status)"
          :label="row.original.status"
        />
      </template>
      <template #score-cell="{ row }">
        <span class="tabular-nums text-sm">{{ row.original.score.toFixed(2) }}</span>
      </template>
      <template #discoveredAtUtc-cell="{ row }">
        <span class="tabular-nums text-xs text-muted">
          {{ formatDateTime(row.original.discoveredAtUtc) }}
        </span>
      </template>
      <template #validatedAtUtc-cell="{ row }">
        <span class="tabular-nums text-xs text-muted">
          {{ formatDateTime(row.original.validatedAtUtc) }}
        </span>
      </template>

      <template #empty>
        <div class="py-10 text-center text-sm text-muted">
          No candidates match these filters.
        </div>
      </template>
    </UTable>

    <ServerPagination
      v-model:page="page"
      :total="total"
      :page-size="pageSize"
      :pending="pending"
      :capped="totalCapped"
      class="border-t border-default px-4 py-3"
    />
  </UCard>
</template>
