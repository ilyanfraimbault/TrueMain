<script setup lang="ts">
import type { ChampionBuildSummary } from '#shared/types/champion-build-summary'
import type {
  ChampionStaticData,
  RuneTreeResponse,
  StaticItemData,
  StaticSummonerSpellData,
} from '#shared/types/static-data'
import type { ChampionPosition } from '#shared/utils/positions'
import type { ChampionPanelSnapshots } from '~/composables/useChampionPanelSnapshots'

// The champion page's right sidebar: the champion's truemains, the
// account-vs-mains comparison and the build in words. Below xl it stacks
// under the main column. The matchups are the main column's spread.
//
// Side by side (xl), the build column runs several viewports long, so the
// rail follows the scroll under the floating header (the same offset as the
// page's scroll-padding-top), but only while it fits in the viewport: a
// taller rail scrolls with the page, so its end is never out of reach (#2813).
defineProps<{
  championId: number
  position: ChampionPosition | null
  summary: ChampionBuildSummary | null | undefined
  staticData: ChampionStaticData | null | undefined
  itemsMap: Record<number, StaticItemData> | null | undefined
  summonersMap: Record<number, StaticSummonerSpellData> | null | undefined
  runeTree: RuneTreeResponse | null | undefined
  snapshots: ChampionPanelSnapshots
}>()

// A function ref, set as the element hydrates: a string ref is set post-flush,
// which the page's <Suspense> holds until every lazy panel below the fold has
// hydrated, so the rail would not stick before a long scroll.
const railElement = shallowRef<HTMLElement | null>(null)
const sticky = useStickyWhenFits(railElement)

function setRail(element: unknown) {
  railElement.value = element instanceof HTMLElement ? element : null
}
</script>

<template>
  <aside
    :ref="setRail"
    class="min-w-0 space-y-6 xl:top-[calc(var(--ui-header-height)+1.5rem)]"
    :class="sticky && 'xl:sticky'"
  >
    <LazyChampionTruemains
      hydrate-on-visible
      :champion-id="championId"
      :rune-tree="runeTree ?? null"
      v-bind="snapshots.truemainsSnapshot.value"
      @vue:mounted="snapshots.truemainsSnapshot.reveal"
    />

    <!--
      Account-vs-mains head-to-head. Not lazily hydrated: it owns a
      form the user types into, pulls no charting bundle, and takes no
      client-only props — so there is no SSR snapshot to freeze and
      nothing to defer.
    -->
    <ChampionMainsComparison
      :champion-id="championId"
      :position="position"
    />

    <!--
      The build in words. Not lazy: being in the server HTML is the
      point. Last and collapsed: at the top it would read as the same
      build said twice; here it is one click away for the prose reader.
    -->
    <ChampionBuildSummary
      :summary="summary ?? null"
      :items-map="itemsMap"
      :rune-tree="runeTree ?? null"
      :summoners-map="summonersMap"
      :champion-static="staticData ?? null"
    />
  </aside>
</template>
