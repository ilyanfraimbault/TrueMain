<script setup lang="ts">
import type { CompositionBuildRequest, CompositionBuildResponse } from '#shared/contract/api'
import type { ChampionStaticListItem } from '#shared/types/static-data'
import { POSITION_BY_VALUE, type ChampionPosition } from '#shared/utils/positions'

// The matchup page's recommendation, in each of its states: loading, the
// standard-build fallback, no similar games, and the recommendation itself.
const props = defineProps<{
  loading: boolean
  recommendation: CompositionBuildResponse | null
  playedChampionId: number
  playedPosition: ChampionPosition
  playedChampion: ChampionStaticListItem | null
  opponentChampion: ChampionStaticListItem | null
  draftRequest: CompositionBuildRequest | null
  champions: ChampionStaticListItem[]
}>()

/** Owned by the page, because the strip that opens it lives there. */
const gamesDrawerOpen = defineModel<boolean>('gamesDrawerOpen', { required: true })

/**
 * There is exactly one degraded state: the matchup was pinned and
 * **never recorded**, so the API returns zero games rather than relaxing the
 * filter (`CompositionMatchQueryService`: `MatchupFound = !matchupRequested ||
 * selectedMatches.Count > 0`). With no matchup build to render, the champion's
 * standard build is the only thing there is.
 *
 * A *thin* matchup is not a degraded state. The champion page's rule is to
 * show the matchup whatever its volume, with the game count on it, rather than
 * hiding thin sections — a pair often holds only a handful of games, so a
 * floor would withhold the matchup build for most pairs. The build always
 * renders, and `RecommendationPanel` qualifies it in place with its own
 * low-sample tooltip.
 */
const matchupMissing = computed(() =>
  props.recommendation !== null
  && props.recommendation.matchupRequested
  && !props.recommendation.matchupFound)

/** Tooltip on the standard build's warning dot — the whole explanation, in one line. */
const missingMatchupNotice = computed(() => {
  const champion = props.playedChampion?.name ?? 'this champion'
  const opponent = props.opponentChampion?.name ?? 'that champion'
  const roleLabel = POSITION_BY_VALUE.get(props.playedPosition)?.label.toLowerCase() ?? null
  const role = roleLabel ? ` at ${roleLabel}` : ''
  return `No ${champion} vs ${opponent} game${role}, standard build shown`
})
</script>

<template>
  <!-- Any fetch in flight, first or not: the recommendation
       panel's own layout with nothing resolved in it, rather than the previous
       answer dimmed. A cold recommendation is slow, and over
       that span a dimmed panel does not read as loading — it reads as a page
       that dimmed itself, while its stale numbers stay legible enough to be
       taken for the new ones. The header is scaffolded here because the panel
       owning it is what we're waiting for. -->
  <!-- With the matchup pinned, the first answer is the cached matchup slice:
       it lands fast for a cached pair, and the
       composition build replaces it once the draft has refined it. -->
  <BuilderFallbackBuild
    v-if="loading && opponentChampion"
    :champion-id="playedChampionId"
    :position="playedPosition"
    :champion-name="playedChampion?.name ?? null"
    :opponent-champion-id="opponentChampion.championId"
    :opponent-name="opponentChampion.name"
    refining
  />

  <SectionCard v-else-if="loading">
    <template #title>
      <div
        class="flex flex-wrap items-center gap-x-2.5 gap-y-1"
        aria-hidden="true"
      >
        <USkeleton class="size-7 rounded-lg" />
        <USkeleton class="h-4 w-56" />
        <USkeleton class="size-7 rounded-lg" />
      </div>
    </template>
    <ChampionBuildCoreSkeleton />
  </SectionCard>

  <template v-else-if="recommendation">
    <!-- Matchup pinned but never recorded: there is no matchup build to
         render, so this falls back to the champion's baseline one. The whole
         explanation rides in the card's warning-icon tooltip — a banner here
         would be three lines of prose above a build the reader can already see. -->
    <BuilderFallbackBuild
      v-if="matchupMissing"
      :champion-id="playedChampionId"
      :position="playedPosition"
      :champion-name="playedChampion?.name ?? null"
      :notice="missingMatchupNotice"
    />

    <SectionCard
      v-else-if="recommendation.build.gamesConsidered === 0"
      :title="playedChampion ? `Recommended for ${playedChampion.name}` : 'Recommendation'"
    >
      <!-- Description-only: this card's title is an `<h3>` and `UEmpty`'s
           `title` prop renders an `<h2>` — see FallbackBuild.vue. -->
      <UEmpty icon="i-lucide-search-x">
        <template #description>
          <span class="block font-medium text-highlighted">No similar games found</span>
          Nothing recorded for this champion at this position yet.
        </template>
      </UEmpty>
    </SectionCard>

    <!-- Any matchup with at least one game: shown, however thin. The panel
         carries its own low-sample warning dot, so nothing is added here. -->
    <BuilderRecommendationPanel
      v-else
      v-model:games-drawer-open="gamesDrawerOpen"
      :recommendation="recommendation"
      :champion-name="playedChampion?.name ?? null"
      :champion-icon-url="playedChampion?.iconUrl ?? null"
      :opponent-name="opponentChampion?.name ?? null"
      :opponent-icon-url="opponentChampion?.iconUrl ?? null"
      :draft-request="draftRequest"
      :champions="champions"
    />
  </template>
</template>
