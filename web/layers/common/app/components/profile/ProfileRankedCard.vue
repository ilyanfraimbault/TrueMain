<script setup lang="ts">
import type { ApexCutoffReadModel, ProfileRankedReadModel, RankHistoryEntryReadModel } from '#shared/contract/api'
import { rankChartPoints } from '#common/utils/rank-chart'
import { tierColor } from '#common/utils/tiers'

// The player's Solo/Duo standing: rank, record, LP moved over 7 and 30 days,
// and the LP curve over the rank-history window. The site's profile and
// player-scoped champion page read the history from TrueMain; the app's
// dashboard from its own local snapshots. The app adds what only the client
// knows through two slots the site leaves empty: `standing` under the Solo/Duo
// block (the Flex standing), `moves` under the curve (the latest games' LP).
const props = withDefaults(defineProps<{
  ranked: ProfileRankedReadModel | null
  history?: readonly RankHistoryEntryReadModel[]
  /** The region's Grandmaster / Challenger cutoffs over the window, for the curve's apex thresholds. */
  cutoffs?: readonly ApexCutoffReadModel[]
  historyLoading?: boolean
}>(), {
  history: () => [],
  cutoffs: () => [],
  historyLoading: false,
})

const points = computed(() => rankChartPoints(props.history))

const showEmptyChart = computed(
  () => !props.historyLoading && points.value.length === 0 && props.ranked !== null,
)
</script>

<template>
  <section class="relative isolate flex flex-col gap-3 overflow-hidden surface rounded-lg px-4 py-3">
    <span v-if="ranked" class="ambient-rank pointer-events-none absolute inset-0 -z-10" :class="tierColor(ranked.tier)" aria-hidden="true" />
    <h2 class="section-title">
      Ranked Solo/Duo
    </h2>

    <template v-if="ranked">
      <RankSummary
        :tier="ranked.tier"
        :division="ranked.division"
        :league-points="ranked.leaguePoints"
        :wins="ranked.wins"
        :losses="ranked.losses"
        :win-rate="ranked.winRate"
        :size="48"
      />
      <ProfileLpDeltaChips :points="points" />
    </template>
    <p v-else class="text-base text-muted">
      Unranked
    </p>

    <slot name="standing" />

    <USkeleton v-if="historyLoading" class="h-[150px] w-full rounded-md" />

    <p v-else-if="showEmptyChart" class="text-sm text-muted">
      No ranked snapshots in the last 90 days.
    </p>

    <ProfileRankChart
      v-else-if="points.length > 0"
      :points="points"
      :cutoffs="cutoffs"
    />

    <slot name="moves" />
  </section>
</template>
