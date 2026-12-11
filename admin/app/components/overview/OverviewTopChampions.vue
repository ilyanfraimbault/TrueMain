<script setup lang="ts">
// Overview card: top-10 champions by games, from `GET /api/ops/stats/champions`
// (no filters; the endpoint already returns games-desc). Its own request so a
// champions-stats error doesn't blank the totals above.

const {
  data: champions,
  pending: championsPending,
  error: championsError,
} = useOps('/stats/champions')
const { nameFor, pending: staticPending } = useChampionStatic()

const TOP_N = 10
const topChampions = computed(() => {
  const rows = champions.value ?? []
  return rows.slice(0, TOP_N).map(row => ({ label: nameFor(row.championId), value: row.games }))
})

const topChampionsLoading = computed(
  () => championsPending.value || staticPending.value,
)
</script>

<template>
  <UCard :ui="{ root: 'overflow-visible' }">
    <template #header>
      <PanelTitle
        variant="label"
        title="Top champions by games"
        subtitle="Most-played across all tracked data."
      />
    </template>

    <FetchErrorAlert
      v-if="championsError"
      :error="championsError"
      title="Failed to load champion stats"
    />
    <ChartsRankedBarChart
      v-else
      :rows="topChampions"
      name="Games"
      :label-width="120"
      :loading="topChampionsLoading"
      empty-message="No champion games recorded yet."
    />
  </UCard>
</template>
