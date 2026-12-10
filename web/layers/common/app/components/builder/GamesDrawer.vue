<script setup lang="ts">
import type { CompositionBuildRequest } from '#shared/contract/api'
import type {
  ChampionStaticListItem,
  RuneTreeResponse,
  StaticItemData,
  StaticSummonerSpellData,
} from '#shared/types/static-data'

/**
 * Provenance drawer for the composition recommendation (#940): the games the
 * "Games used" stat counts, one row per game (reusing the plain match-history
 * `MatchRow`), each annotated with the similarity score the aggregation
 * weighed it by and the Riot account that piloted it. Ordered the way the
 * selection ordered them — mains first, then best score, recency breaking
 * ties — so the page is a plain paginated slice of that order, never re-sorted
 * client-side.
 *
 * Fetches lazily on open rather than alongside the recommendation itself: the
 * matchup page refires the recommendation on every draft edit (400ms
 * debounce), and hydrating up to a hundred match rows on each keystroke for a
 * panel most visits never open would be paid by everyone (#940).
 */
const props = defineProps<{
  open: boolean
  championId: number | null
  /** Same body the recommendation was fetched with — the draft is the selection's identity. */
  draftRequest: CompositionBuildRequest | null
  championName: string | null
  champions: ChampionStaticListItem[]
  items: Record<number, StaticItemData>
  summonerSpells: Record<number, StaticSummonerSpellData>
  runeTree: RuneTreeResponse | null
}>()

const emit = defineEmits<{
  'update:open': [value: boolean]
}>()

// A full drawer's worth of rows. The API caps a page at 25; this is sized to
// fill the viewport height the drawer now takes rather than to a round number,
// so a typical desktop sees the whole page without scrolling.
const PAGE_SIZE = 13

const { data, isLoading, error, fetchPage, clear } = useCompositionBuildGames()
const page = ref(1)

// The list owns its own scrolling (the drawer body just clips) so a page change
// can put the reader back at the top — landing on page 2 halfway down the list
// reads as "nothing happened".
const listEl = useTemplateRef<HTMLElement>('listEl')

// Identity of the selection the currently-held page was fetched for. The draft
// *is* the identity — same draft, same games — so comparing serialised drafts
// tells us whether what we already have still answers the question.
const draftKey = computed(() =>
  props.draftRequest ? JSON.stringify(props.draftRequest) : null)
const loadedDraftKey = ref<string | null>(null)

function loadPage(targetPage: number) {
  if (props.championId === null || !props.draftRequest) return
  page.value = targetPage
  loadedDraftKey.value = draftKey.value
  void fetchPage(props.championId, props.draftRequest, targetPage, PAGE_SIZE)
    .finally(() => {
      listEl.value?.scrollTo({ top: 0 })
    })
}

// Fetch on open — but only when what we hold no longer answers the current
// draft. Reopening the drawer on an unchanged draft used to re-pay the whole
// fetch for a page already sitting in memory.
watch(() => props.open, (isOpen) => {
  if (!isOpen) return
  if (data.value && loadedDraftKey.value === draftKey.value) return
  loadPage(1)
})

// Watched on the serialised draft, not the object: the parent re-creates the
// request object on every draft edit, so a deep watch on the reference fired
// on re-renders that changed nothing and reset the reader to page 1.
watch(draftKey, () => {
  if (props.open) loadPage(1)
})

onBeforeUnmount(clear)

const title = computed(() =>
  props.championName ? `Games used for ${props.championName}` : 'Games used')

// Profile icons are keyed by the *current* Data Dragon version, not by the
// patch the games were played on: `data.patch` is a game version ("15.14"),
// and Data Dragon has no `15.14.1` bundle for every one of those — the icon
// 404s, which read as an endless spinner next to every pilot.
const { data: ddragonVersions } = useDDragonVersions()
const iconPatch = computed(() => ddragonVersions.value?.[0] ?? data.value?.patch ?? null)

// vaul cancels the dialog's own focus on open (it prevents `openAutoFocus`), so
// focus stayed on the eye button behind the overlay and Tab walked the page
// underneath (#2729). Focus the drawer itself instead: a screen reader
// announces its title and description, and the dialog's focus trap, which
// only holds focus once it is inside, keeps Tab and Shift+Tab in the drawer.
// Closing still hands focus back to the eye. `aria-modal` says the same to a
// screen reader's virtual cursor: the page behind is out of reach.
const DRAWER_CONTENT = {
  'aria-modal': 'true',
  onOpenAutoFocus: (event: Event) => {
    if (event.target instanceof HTMLElement) event.target.focus({ preventScroll: true })
  },
}
</script>

<template>
  <UDrawer
    :open="open"
    direction="right"
    handle-only
    :content="DRAWER_CONTENT"
    :title="title"
    description="The games this build was computed from, in the order the selection picked them."
    :ui="{
      // Wide enough for a MatchRow to clear its @xl tier, where the row shows
      // both team compositions — the reason to open this drawer at all.
      content: 'w-full sm:max-w-2xl',
      // `handleOnly` above: without it vaul treats a drag anywhere in the
      // content as a drag on the drawer, so dragging a *horizontally scrolling*
      // child — the player selector inside an expanded MatchRow — slid the
      // drawer shut instead of scrolling. Closing still works from the handle,
      // the overlay and Escape.
      // The drawer owns the full viewport height: the game list scrolls inside
      // the body and the pagination stays pinned in the footer, instead of the
      // whole column scrolling and the pager drifting off the bottom.
      container: 'h-full min-h-0 gap-3 overflow-hidden',
      body: 'min-h-0 flex-1 overflow-hidden',
      footer: 'shrink-0',
    }"
    @update:open="emit('update:open', $event)"
  >
    <template #body>
      <div
        ref="listEl"
        class="flex h-full flex-col gap-2 overflow-y-auto pb-1"
      >
        <FetchErrorAlert
          :error="error"
          title="Failed to load the games"
        />

        <p
          v-if="data?.truncatedGames"
          class="text-xs text-muted"
        >
          {{ data.truncatedGames }} older {{ data.truncatedGames === 1 ? 'game also counts' : 'games also count' }} in this build. Their details are no longer kept.
        </p>

        <!-- Skeletons on *every* fetch, not just the first: a page change goes
             to the server (each page hydrates its own match rows), and holding
             the previous page on screen meanwhile made clicking "2" look like
             a dead button. -->
        <template v-if="isLoading">
          <MatchRowSkeleton v-for="i in PAGE_SIZE" :key="`games-drawer-skel-${i}`" />
        </template>

        <template v-else-if="data">
          <UEmpty
            v-if="data.games.length === 0"
            size="sm"
            icon="i-lucide-list-x"
            description="No sampled games to show."
          />

          <BuilderGamesDrawerGame
            v-for="game in data.games"
            :key="game.match.matchId"
            :game="game"
            :champions="champions"
            :items="items"
            :summoner-spells="summonerSpells"
            :rune-tree="runeTree"
            :icon-patch="iconPatch"
          />

        </template>
      </div>
    </template>

    <!-- Pagination lives in the footer, outside the scrolling body, so it stays
         pinned to the bottom of the drawer whatever the page is showing.
         Centred via the `list` slot, not a `justify-center` on the component:
         UPagination's root is a bare <nav> with no display of its own, so a
         justify-* class there is inert — the flex row is the list inside it. -->
    <template #footer>
      <UPagination
        v-if="data && data.total > data.pageSize"
        aria-label="Game list pages"
        :page="page"
        :total="data.total"
        :items-per-page="data.pageSize"
        :sibling-count="1"
        color="neutral"
        variant="ghost"
        active-color="primary"
        active-variant="soft"
        :ui="{ list: 'justify-center' }"
        @update:page="loadPage"
      />
    </template>
  </UDrawer>
</template>
