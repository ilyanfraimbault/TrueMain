<script setup lang="ts">
import type {
  ChampionStaticListItem,
  RuneTreeResponse,
  StaticItemData,
  StaticSummonerSpellData,
} from '#shared/types/static-data'
import type { FavoriteTruemain } from '#common/utils/favorites'
import { formatPercentage } from '#shared/utils/percentages'
import { truemainProfilePath } from '#shared/utils/truemain-path'
import { platformIdToRegion } from '#shared/utils/region'
import { formatRank } from '#shared/utils/ranks'

// One followed player on the favorites view: identity + ranked summary from
// the profile endpoint, then their latest games rendered with the shared
// <MatchRow> used by the profile page's match history.
const props = withDefaults(defineProps<{
  favorite: FavoriteTruemain
  /** Static bundle, fetched once by the page and shared across every card. */
  champions: ChampionStaticListItem[]
  items: Record<number, StaticItemData>
  summonerSpells: Record<number, StaticSummonerSpellData>
  runeTree: RuneTreeResponse | null
  patch: string | null
  /** How many recent games to show per player. */
  matchCount?: number
}>(), {
  matchCount: 3,
})

const nameTag = computed(() => props.favorite.nameTag)

// ─── Fan-out bound (#872) ──────────────────────────────────────────────────
// Both fetches below are per-card, so a full list of 30 favorites used to fire
// ~60 requests in one tick — the only navigation in the app that multiplies
// like that. They are gated on the card approaching the viewport instead: the
// stored identity already draws the header, and the ranked line plus the match
// rows stay on their skeletons until the card's own fetches resolve, so a
// not-yet-fetched card reads as loading and never as a zeroed one.
//
// `hydrate-on-visible` cannot do this job here: the list is rendered after the
// `localStorage` read in `onMounted`, so these cards are never hydrated from
// server markup and Vue never consults a lazy-hydration strategy — see
// `useVisibleOnce`.
const cardEl = ref<HTMLElement | null>(null)
const visible = useVisibleOnce(cardEl)

const {
  data: profile,
  isInitialLoading: profileLoading,
  notFound: profileNotFound,
  error: profileError,
} = useTruemainProfile(nameTag, { enabled: visible })

const {
  matches,
  isInitialLoading: matchesLoading,
  notFound: matchesNotFound,
  error: matchesError,
} = useTruemainMatches(nameTag, 1, { pageSize: props.matchCount, enabled: visible })

const profileHref = computed(() => truemainProfilePath(nameTag.value))

// Identity falls back to what was stored when the player was followed, so the
// card has a name to show before (and even if) the profile fetch resolves.
// The live profile once it has loaded, the snapshot taken when the player was
// followed until then. No `?? 0` on the icon: id 0 does not exist, and
// `Account` draws the user glyph for a missing one instead of requesting it.
const identity = computed(() => ({
  gameName: profile.value?.identity.gameName ?? props.favorite.gameName,
  tagLine: profile.value?.identity.tagLine ?? props.favorite.tagLine,
  profileIconId: profile.value?.identity.profileIconId ?? props.favorite.profileIconId,
}))

const region = computed(() =>
  platformIdToRegion(profile.value?.identity.platformId) ?? props.favorite.region)

const ranked = computed(() => profile.value?.ranked ?? null)
const rankedLabel = computed(() => {
  const value = ranked.value
  return value ? formatRank(value.tier, value.division, { lp: value.leaguePoints }) : null
})

const winRateLabel = computed(() => {
  const value = ranked.value
  return value?.winRate == null ? null : formatPercentage(value.winRate, 0)
})

// MatchRow needs the whole static bundle to draw items, spells and runes —
// keep the skeletons up until every part has landed.
const staticBundleReady = computed(() =>
  props.champions.length > 0
  && Object.keys(props.items).length > 0
  && Object.keys(props.summonerSpells).length > 0
  && (props.runeTree?.styles.length ?? 0) > 0,
)
</script>

<template>
  <section ref="cardEl" class="surface overflow-hidden rounded-lg">
    <!-- Player header -->
    <div class="flex items-center gap-3 border-b border-default/60 px-3 py-2.5">
      <Account
        :identity="identity"
        :region="region"
        :patch="patch"
        size="lg"
        :to="profileHref"
        class="surface-hover -m-1 flex-1 rounded-md border border-transparent p-1"
      >
        <template #subline>
          <USkeleton v-if="profileLoading" class="h-3 w-28" />
          <!-- A failed read is not "Unranked" (#2476). -->
          <span v-else-if="profileError && !profile" class="text-xs text-muted">Rank unavailable</span>
          <span v-else-if="rankedLabel" class="text-xs text-muted tabular-nums">
            {{ rankedLabel }}
            <template v-if="winRateLabel"> · {{ winRateLabel }} WR</template>
          </span>
          <span v-else class="text-xs text-muted">Unranked</span>
        </template>
      </Account>

      <RankIcon v-if="ranked" :tier="ranked.tier" :size="28" class="shrink-0" />

      <FavoriteToggle
        :game-name="favorite.gameName"
        :tag-line="favorite.tagLine"
        :region="favorite.region"
        :profile-icon-id="favorite.profileIconId"
      />
    </div>

    <!-- Latest games -->
    <div class="space-y-1.5 p-2">
      <!-- `xs` and no icon: this card holds three match rows in a narrow
           column, and an icon chip plus the default block padding would make
           the empty state taller than the list it replaces. -->
      <template v-if="profileNotFound">
        <UEmpty
          size="xs"
          description="This player is no longer tracked. Unfollow them to clean up the list."
        />
      </template>
      <!-- Only a 404 means the player is gone; an outage is said as one (#2476). -->
      <template v-else-if="matchesError && matches.length === 0">
        <UEmpty
          size="xs"
          description="Their latest games could not be loaded. Try again in a moment."
        />
      </template>
      <template v-else-if="matchesLoading || !staticBundleReady">
        <MatchRowSkeleton v-for="i in matchCount" :key="`fav-skel-${i}`" />
      </template>
      <template v-else-if="matchesNotFound || matches.length === 0">
        <UEmpty
          size="xs"
          description="No tracked matches yet."
        />
      </template>
      <template v-else>
        <MatchRow
          v-for="match in matches"
          :key="match.matchId"
          :match="match"
          :champions="champions"
          :items="items"
          :summoner-spells="summonerSpells"
          :rune-tree="runeTree!"
          :name-tag="nameTag"
        />
        <NuxtLink
          :to="profileHref"
          class="block px-1 pt-1 text-center text-xs font-medium text-primary hover:underline"
        >
          Full match history
        </NuxtLink>
      </template>
    </div>
  </section>
</template>
