<script setup lang="ts">
// The truemains leaderboard, as the site and the desktop app both render it
// (#1732): each app's route file wraps this with its own head tags and nothing
// else.
import type { LeaderboardSort, RegionSlug } from '#shared/types/leaderboard'
import type { ChampionPosition } from '#shared/utils/positions'
import { REGION_SLUGS } from '#shared/types/leaderboard'
import { parseLeaderboardSort } from '#shared/utils/leaderboard-sort'

const LEADERBOARD_PAGE_SIZE = 25
const VALID_REGIONS: ReadonlySet<RegionSlug> = new Set(REGION_SLUGS)

const route = useRoute()

// URL state — shared coercion helpers with champions/index.vue + the matches
// feed: invalid values fall back to "no filter" / page 1 instead of
// reflecting attacker-controlled query params back through the API.
const { currentPage, setPage } = useRoutePage()

const filterRegion = computed<RegionSlug | null>(() => {
  const raw = Array.isArray(route.query.region) ? route.query.region[0] : route.query.region
  return typeof raw === 'string' && VALID_REGIONS.has(raw as RegionSlug) ? (raw as RegionSlug) : null
})

const filterPosition = useRouteQueryPosition()
const filterChampionId = useRouteQueryChampionId()

// OTP-only toggle — a truthy `?otpOnly=` narrows the list to one-trick ponies.
// Read tolerantly (`true`/`1`) so a hand-typed or legacy link still resolves,
// but only ever written back as the canonical `true`.
const filterOtpOnly = computed<boolean>(() => {
  const raw = Array.isArray(route.query.otpOnly) ? route.query.otpOnly[0] : route.query.otpOnly
  return raw === 'true' || raw === '1'
})

// Ranking column. A known server order switches away from the default ranked
// standing; anything else (including a hand-typed value) falls back to `rank`,
// which also keeps the canonical URL free of a redundant `?sort=rank`.
const sort = computed<LeaderboardSort>(() => {
  const raw = Array.isArray(route.query.sort) ? route.query.sort[0] : route.query.sort
  return parseLeaderboardSort(raw)
})

// Any filter change drops `?page=` — staying on page 5 after narrowing the
// filter set risks landing past the new total.
const patchRouteQuery = usePatchRouteQuery()
const setQueryFilter = (name: string, value: string | null) => patchRouteQuery({ [name]: value }, { resetPage: true })

async function setRegion(next: RegionSlug | null) {
  await setQueryFilter('region', next)
}

async function setPosition(next: ChampionPosition | null) {
  await setQueryFilter('position', next)
}

async function setChampionId(next: number | null) {
  await setQueryFilter('championId', next ? String(next) : null)
}

async function setOtpOnly(next: boolean) {
  // Drop the param entirely when off so the default (all truemains) has a clean
  // URL and shares the unfiltered cache key.
  await setQueryFilter('otpOnly', next ? 'true' : null)
}

// Re-ranking reshuffles the whole list, so it resets to page 1 like any other
// filter change (setQueryFilter drops `?page=`). The table's sortable headers
// call this; a click on the column already sorting is not a change, and must
// not throw the reader back to page 1.
async function setSort(next: LeaderboardSort) {
  if (next === sort.value) return
  await setQueryFilter('sort', next === 'rank' ? null : next)
}

// ─── Leaderboard fetch ────────────────────────────────────────────────────
const {
  rows,
  total,
  pageSize,
  isInitialLoading: leaderboardInitialLoading,
  isLoading: leaderboardLoading,
  error: leaderboardError,
  staleError: leaderboardStaleError,
  refresh: refreshLeaderboard,
  ready: leaderboardReady,
} = useTruemainsLeaderboard(currentPage, {
  pageSize: LEADERBOARD_PAGE_SIZE,
  // A failed filter, sort or page click keeps the previous rows (#1668).
  refetchFailureTitle: 'Could not update the leaderboard',
  region: filterRegion,
  position: filterPosition,
  championId: filterChampionId,
  otpOnly: filterOtpOnly,
  sort,
})

// ─── Static lookups ───────────────────────────────────────────────────────
// The champion list backs the row's top-3 icon lookup and the header's
// unified search — one shared `champion-static-list` cache (warmed by the
// prefetch plugin), so there's no duplicate /api/static/champions request.
const { data: champions } = useChampionStaticList()

const { data: versions } = useDDragonVersions()
const latestPatch = computed(() => versions.value?.[0] ?? null)

// Rune tree + item icons for each row's main-champion build.
const { runeTree, itemsMap } = useBuildAssets(latestPatch)

// Map keyed lookup for the row's top-3 — avoids a linear scan per icon.
const championsById = useChampionsById(champions)

// A client-side navigation keeps the outgoing page under the loading bar until
// the leaderboard is in (#1689); the static lookups keep their skeleton.
await leaderboardReady
</script>

<template>
  <div class="mx-auto w-full max-w-6xl space-y-6 p-4 md:p-6">
    <PageHeader
      eyebrow="Leaderboard"
      title="Truemains"
    />

    <AppSearch
      variant="field"
      champion-mode="filter"
      :active-champion-id="filterChampionId"
      placeholder="Search a champion or player…"
      @filter-champion="setChampionId"
    />

    <LeaderboardFilters
      :region="filterRegion"
      :position="filterPosition"
      :otp-only="filterOtpOnly"
      @update:region="setRegion"
      @update:position="setPosition"
      @update:otp-only="setOtpOnly"
    />

    <FetchErrorAlert
      :error="leaderboardError"
      title="Failed to load the leaderboard"
    />

    <StaleContentNotice
      :error="leaderboardStaleError"
      subject="the previous results"
      :on-retry="() => refreshLeaderboard()"
    />

    <UEmpty
      v-if="!leaderboardInitialLoading && rows.length === 0 && !leaderboardError"
      size="sm"
      icon="i-lucide-filter-x"
      description="No truemains match these filters yet."
    />

    <!-- The page awaits its first page of rows (above), so the table is never
         cold here; a refetch keeps the rows and runs the bar under the header. -->
    <LeaderboardTruemainsTable
      v-else-if="rows.length > 0"
      :rows="rows"
      :sort="sort"
      :loading="leaderboardLoading && !leaderboardInitialLoading"
      :champions-by-id="championsById"
      :rune-tree="runeTree"
      :items-map="itemsMap"
      :patch="latestPatch"
      @update:sort="setSort"
    />

    <div v-if="!leaderboardInitialLoading && total > pageSize" class="flex justify-center pt-2">
      <UPagination
        aria-label="Leaderboard pages"
        :page="currentPage"
        :total="total"
        :items-per-page="pageSize"
        :sibling-count="1"
        color="neutral"
        variant="ghost"
        active-color="primary"
        active-variant="soft"
        @update:page="setPage"
      />
    </div>
  </div>
</template>
