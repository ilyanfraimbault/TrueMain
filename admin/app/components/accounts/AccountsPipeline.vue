<script setup lang="ts">
// Pipeline tab of the Accounts hub — the read-only view over
// `main_candidates`: New → Scored → Queued → Processing → Validated, on top
// of the throughput charts that say whether the funnel is
// moving at all. Searchable by Riot ID / PUUID / champion id, filterable by
// status + region, server-paged; a row click opens a slide-over with the exact
// pipeline stage, timestamps, ingested match count and the linked manual seed
// request (if one brought the account in).
//
// Read-only — no write actions (use "Add mains" to queue a request).
//
// Each card is its own component — <AccountsPipelineThroughput>,
// <AccountsPipelineCandidates> and the <AccountsCandidateDetail> slide-over — and
// each card owns its fetches; this one wires them to the hub.
import type { CandidateDetailReadModel } from '#site-shared/contract/api'

// Both cards expose `refresh`/`pending`; `defineExpose` hands back a proxy that
// unwraps refs, which is what keeps the navbar spinner reactive.
interface PipelineCard { refresh: () => void, pending: boolean }
const throughput = ref<PipelineCard | null>(null)
const candidates = ref<PipelineCard | null>(null)

// --- Refresh every panel at once --------------------------------------------
// Exposed so the hub's single navbar refresh button drives whichever tab is open.
const anyPending = computed(() =>
  (candidates.value?.pending ?? false) || (throughput.value?.pending ?? false),
)
function refreshAll() {
  candidates.value?.refresh()
  throughput.value?.refresh()
}
defineExpose({ refresh: refreshAll, pending: anyPending })

// =============================================================================
// Candidate detail slide-over (Data Quality pattern: imperative + deep-linkable)
// =============================================================================
const {
  detailOpen,
  detail,
  detailPending,
  detailError,
  detailErrorTraceId,
  openDetail,
} = useDeepLinkedDetail<CandidateDetailReadModel>({
  queryKey: 'candidate',
  fetch: id => opsCall('get', '/candidates/{id}', { path: { id } }),
  notFoundMessage: id => `No candidate found with id "${id}".`,
  loadErrorMessage: 'Failed to load candidate detail.',
})
</script>

<template>
  <AccountsPipelineThroughput ref="throughput" />
  <AccountsPipelineCandidates ref="candidates" @select="openDetail" />
  <AccountsCandidateDetail
    v-model:open="detailOpen"
    :detail="detail"
    :pending="detailPending"
    :error="detailError"
    :error-trace-id="detailErrorTraceId"
  />
</template>
