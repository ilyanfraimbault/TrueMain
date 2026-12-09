<script setup lang="ts">
// The matchup page, as the site and the desktop app both render it (#1732):
// each app's route file wraps this with its own head tags and nothing else.
import { isChampionPosition } from '#shared/utils/positions'

const route = useRoute()
const router = useRouter()

// ─── Draft state ─────────────────────────────────────────────────────────────

function queryChampionId(value: unknown): number | null {
  const parsed = Number(value)
  return Number.isInteger(parsed) && parsed > 0 ? parsed : null
}

const initialPosition = typeof route.query.position === 'string' ? route.query.position : ''
const {
  playedPosition,
  allySlots,
  enemySlots,
  playedChampionId,
  opponentChampionId,
  contextAllySlots,
  contextEnemySlots,
  hasContextPicks,
  clearContext,
  setAlly,
  setEnemy,
} = useMatchupDraft({
  position: isChampionPosition(initialPosition) ? initialPosition : null,
  championId: queryChampionId(route.query.champion),
  opponentChampionId: queryChampionId(route.query.opponent),
})

// Deep-link the matchup (champion, role, opponent) so a matchup is shareable.
// The eight remaining slots stay ephemeral — a full draft in the URL is noise.
//
// Built from the current query rather than from scratch, the same way
// `useChampionFilters.setFilter` and `useRouteFilterSetter` do: this watcher
// owns exactly three keys and must not evict anything else the URL carries
// (`utm_source`, `ref`, a future `?elo=`) on the first pick.
watch([playedChampionId, playedPosition, opponentChampionId], ([champion, position, opponent]) => {
  const query = { ...route.query }
  if (champion) query.champion = String(champion)
  else delete query.champion
  if (position) query.position = position
  else delete query.position
  if (opponent) query.opponent = String(opponent)
  else delete query.opponent
  void router.replace({ query })
})

// ─── Reference data ──────────────────────────────────────────────────────────

const { data: staticList, error: staticError } = useChampionStaticList()
const champions = computed(() => staticList.value ?? [])
const championsById = useChampionsById(champions)

const playedChampion = computed(() =>
  playedChampionId.value === null ? null : championsById.value.get(playedChampionId.value) ?? null)

const opponentChampion = computed(() =>
  opponentChampionId.value === null ? null : championsById.value.get(opponentChampionId.value) ?? null)

// ─── Live recommendation ─────────────────────────────────────────────────────

const { isLoading, error, staleError, recommendation, shownDraftRequest, retryDraft } = useMatchupRecommendation({
  playedChampionId,
  playedPosition,
  opponentChampionId,
  allySlots: contextAllySlots,
  enemySlots: contextEnemySlots,
})

// The provenance drawer's open state lives here because the two halves of it sit
// in different components: the button is in the stat line above (#1111), the
// drawer itself stays in `RecommendationPanel`, which already fetches the item /
// rune / spell maps it needs at the recommendation's patch.
const gamesDrawerOpen = ref(false)

const isDraftReady = computed(() => playedChampionId.value !== null && playedPosition.value !== null)

// The three picks the tool needs, in the board's order, each checked once made
// (#2726). The empty page used to be ten blank cards with nothing saying what
// they lead to; the cards themselves stay wordless (#1067, #1071).
const steps = computed(() => [
  { label: 'Choose your role', done: playedPosition.value !== null },
  { label: 'Pick your champion', done: playedChampionId.value !== null },
  { label: 'Pick your lane opponent', done: opponentChampionId.value !== null },
])
const stepsLeft = computed(() => steps.value.some(step => !step.done))
</script>

<template>
  <div class="mx-auto max-w-6xl space-y-6 p-4 md:p-6">
    <PageHeader
      eyebrow="Draft tools"
      title="Matchup"
      description="Pick your champion and your lane opponent: the recommended build rebuilds live from real games of that exact matchup, refined by the rest of the draft."
    />

    <FetchErrorAlert
      :error="staticError"
      title="Failed to load the champion list"
    />

    <BuilderDraftBoard
      :champions="champions"
      :played-position="playedPosition"
      :ally-slots="allySlots"
      :enemy-slots="enemySlots"
      :has-picks="hasContextPicks"
      :lane="recommendation?.lane ?? null"
      :lane-loading="isLoading"
      :lane-failed="error != null && !isLoading"
      @update:played-position="playedPosition = $event"
      @update:ally="setAlly"
      @update:enemy="setEnemy"
      @clear="clearContext"
    />

    <UEmpty
      v-if="stepsLeft"
      variant="naked"
      size="sm"
      icon="i-lucide-swords"
      title="Three picks build the matchup"
      data-testid="matchup-steps"
    >
      <template #body>
        <ol class="flex flex-col gap-1.5 text-sm sm:flex-row sm:gap-5">
          <li
            v-for="step in steps"
            :key="step.label"
            class="flex items-center gap-1.5 whitespace-nowrap"
            :class="step.done ? 'text-muted' : 'text-default'"
          >
            <UIcon
              :name="step.done ? 'i-lucide-circle-check' : 'i-lucide-circle-dashed'"
              class="size-4 shrink-0"
              :class="step.done ? 'text-primary' : 'text-dimmed'"
            />
            <span>
              <span
                v-if="step.done"
                class="sr-only"
              >Done:</span>
              {{ step.label }}
            </span>
          </li>
        </ol>
      </template>
    </UEmpty>

    <!-- The page's one line of numbers (#1111): the recommendation's sample.
         Mounted on the champion / role / opponent triple alone, so it survives
         the standard-build fallback below — exactly the state where a reader
         needs to know how much (or how little) is behind the page. -->
    <BuilderMatchupStats
      v-if="playedChampionId !== null && playedPosition !== null && opponentChampionId !== null"
      :position="playedPosition"
      :champion-name="playedChampion?.name ?? null"
      :opponent-name="opponentChampion?.name ?? null"
      :recommendation="recommendation ?? null"
      :draft-request="shownDraftRequest"
      :loading="isLoading"
      @show-games="gamesDrawerOpen = true"
    />

    <FetchErrorAlert
      :error="error"
      title="Failed to load the recommendation"
      :on-retry="retryDraft"
    />

    <StaleContentNotice
      v-if="isDraftReady && !isLoading"
      :error="staleError"
      subject="the previous recommendation"
      :on-retry="retryDraft"
    />

    <BuilderMatchupRecommendation
      v-if="playedChampionId !== null && playedPosition !== null"
      v-model:games-drawer-open="gamesDrawerOpen"
      :loading="isLoading"
      :recommendation="recommendation"
      :played-champion-id="playedChampionId"
      :played-position="playedPosition"
      :played-champion="playedChampion"
      :opponent-champion="opponentChampion"
      :draft-request="shownDraftRequest"
      :champions="champions"
    />
  </div>
</template>
