<script setup lang="ts">
// The matchup page, as the site and the desktop app both render it (#1732):
// each app's route file wraps this with its own head tags and nothing else.
import { POSITIONS, POSITION_OPTIONS, isChampionPosition, type ChampionPosition } from '#shared/utils/positions'

const route = useRoute()
const router = useRouter()

// ─── Draft state ─────────────────────────────────────────────────────────────

function queryChampionId(value: unknown): number | null {
  const parsed = Number(value)
  return Number.isInteger(parsed) && parsed > 0 ? parsed : null
}

const initialPosition = typeof route.query.position === 'string' ? route.query.position : ''
const playedPosition = ref<ChampionPosition | null>(
  isChampionPosition(initialPosition) ? initialPosition : null,
)

function emptySlots(): Record<ChampionPosition, number | null> {
  return Object.fromEntries(POSITIONS.map(position => [position, null])) as Record<ChampionPosition, number | null>
}

/**
 * The ten cards, one slot per team and lane. The role picked in the centre is
 * the only thing that says whose cards are the matchup: the ally card on that
 * lane is the player's champion, the enemy card across is the role opponent.
 * Changing the role re-reads the same ten picks — nothing is cleared, and a
 * card's click never changes the role.
 */
const allySlots = ref(emptySlots())
const enemySlots = ref(emptySlots())
if (playedPosition.value) {
  allySlots.value[playedPosition.value] = queryChampionId(route.query.champion)
  enemySlots.value[playedPosition.value] = queryChampionId(route.query.opponent)
}

const playedChampionId = computed(() =>
  playedPosition.value === null ? null : allySlots.value[playedPosition.value])
/**
 * The one pick that hard-filters the sampled games. The request carries it
 * apart from the eight context slots, folded back into the enemies only when
 * it is built.
 */
const opponentChampionId = computed(() =>
  playedPosition.value === null ? null : enemySlots.value[playedPosition.value])

/** A team's picks minus the matchup's lane (an ally on the player's own position is rejected by the API). */
function contextOf(slots: Record<ChampionPosition, number | null>) {
  const position = playedPosition.value
  return position === null ? slots : { ...slots, [position]: null }
}
const contextAllySlots = computed(() => contextOf(allySlots.value))
const contextEnemySlots = computed(() => contextOf(enemySlots.value))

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

/** Clears the eight context picks; the matchup's two cards stay. */
function resetContext() {
  const position = playedPosition.value
  const keep = (slots: Record<ChampionPosition, number | null>) => {
    const next = emptySlots()
    if (position) next[position] = slots[position]
    return next
  }
  allySlots.value = keep(allySlots.value)
  enemySlots.value = keep(enemySlots.value)
}

const hasContextPicks = computed(() =>
  POSITION_OPTIONS.some(option =>
    contextAllySlots.value[option.value] !== null || contextEnemySlots.value[option.value] !== null))

function setAlly(position: ChampionPosition, championId: number | null) {
  allySlots.value[position] = championId
}

function setEnemy(position: ChampionPosition, championId: number | null) {
  enemySlots.value[position] = championId
}
</script>

<template>
  <div class="mx-auto max-w-6xl space-y-6 p-4 md:p-6">
    <PageHeader
      eyebrow="Draft tools"
      title="Matchup"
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
      @update:played-position="playedPosition = $event"
      @update:ally="setAlly"
      @update:enemy="setEnemy"
      @clear="resetContext"
    />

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
      :loading="isLoading"
      @show-games="gamesDrawerOpen = true"
    />

    <FetchErrorAlert
      :error="error"
      title="Failed to load the recommendation"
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
