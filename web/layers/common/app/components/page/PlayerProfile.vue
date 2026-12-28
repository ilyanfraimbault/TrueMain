<script setup lang="ts">
import type { MatchSummaryReadModel, PersonaTagReadModel } from '#shared/contract/api'
import { playerPath } from '#shared/utils/player-path'
import type { FormReference } from '#common/utils/match-form'
import { formTiles, RECENT_GAMES } from '#common/utils/match-form'
import type { AccountIdentity } from '#common/components/Account.vue'

/**
 * A player's profile, one page on both apps: the site's `/truemains/{nameTag}`
 * and, in the desktop app, the dashboard (the player in the client) and any
 * other player's profile. The desktop dashboard's layout: a banner on a
 * splash, four form tiles read from the games on screen, the match history, and
 * an 18rem column of cards beside it.
 *
 * What differs between the hosts goes in slots — the header row (a breadcrumb
 * and filters on a profile, the dashboard's title and queue switch), the
 * history (TrueMain's paged list, or the client's), the column's cards (the
 * truemain score on the site, the champions' form in the app) — and the banner's art is
 * resolved by the host: the champion a true main mains on a profile, the skin
 * the player chose in the client on the dashboard (TrueMain cannot read it).
 * The player is drawn by `Account`, at its profile-header size.
 */
const props = withDefaults(defineProps<{
  identity: AccountIdentity
  /** Data Dragon patch for the profile icon; null until the version list has loaded. */
  patch: string | null
  /** The known player this account belongs to, linking to all their accounts. */
  persona?: PersonaTagReadModel | null
  splashUrl?: string | null
  splashPosition?: string
  /** The games the form tiles read, newest first. */
  matches: MatchSummaryReadModel[]
  /** The tier the tiles are set against, where the host knows it: the app's dashboard. */
  formReference?: FormReference | null
  loading?: boolean
}>(), {
  persona: null,
  splashUrl: null,
  splashPosition: '68% 22%',
  loading: false,
  formReference: null,
})

defineSlots<{
  'header'?: () => unknown
  'title-actions'?: () => unknown
  'actions'?: () => unknown
  /**
   * A card beside the banner. It turns the page into a board: two rows of
   * two columns, one gutter everywhere, each row's columns ending together.
   */
  'lead'?: () => unknown
  /** Under the banner, in its column: only on a board. */
  'strip'?: () => unknown
  'history'?: () => unknown
  'aside'?: () => unknown
}>()

const tiles = computed(() => formTiles(props.matches, props.formReference))
const hint = computed(() => `Last ${RECENT_GAMES} games against the average over ${props.matches.length}`)
</script>

<template>
  <div class="flex flex-col" :class="$slots.lead ? 'gap-3' : 'gap-4'">
    <slot name="header" />

    <div class="grid grid-cols-1" :class="$slots.lead ? 'gap-3 md:grid-cols-[minmax(0,1fr)_17.5rem] 2xl:grid-cols-[minmax(0,1fr)_22rem]' : ''">
      <div class="flex min-w-0 flex-col gap-3">
        <PageHero
          class="flex-1"
      :splash-url="splashUrl"
      :splash-position="splashPosition"
    >
      <template #identity>
        <Account
          :identity="identity"
          :patch="patch"
          size="xl"
          :to="false"
          :ui="{
            avatar: 'shadow-lg ring-1 ring-white/10',
            body: '[text-shadow:0_1px_12px_rgb(0_0_0/0.6)]',
            subline: 'mt-1 flex-wrap gap-2 text-sm text-muted',
          }"
        >
          <template #name>
            <div class="flex min-w-0 items-center gap-2">
              <!-- On a phone the Riot ID wraps, at the tag first, instead of
                   truncating: a shared profile has to say whose it is. -->
              <h1 class="truncate text-[28px] font-semibold leading-tight text-highlighted max-sm:whitespace-normal max-sm:text-2xl max-sm:wrap-anywhere">
                {{ identity.gameName }}<wbr><span
                  v-if="identity.tagLine"
                  class="font-medium text-muted"
                >#{{ identity.tagLine }}</span>
              </h1>
              <slot name="title-actions" />
            </div>
          </template>

          <!-- The region flag (drawn by `Account`) and the known player, nothing
               else: the rank, the level and the truemained champion are on the
               page already — the ranked card, the splash, the Truemain score
               card — and repeating them here would be noise. -->
          <template
            v-if="persona"
            #subline
          >
            <ULink
              :to="playerPath(persona.slug)"
              :aria-label="`All of ${persona.displayName}'s accounts`"
              class="flex items-center gap-1.5 font-semibold text-highlighted hover:text-primary"
            >
              <SkeletonImage
                v-if="persona.pictureUrl"
                :src="persona.pictureUrl"
                alt=""
                width="20"
                height="20"
                class="size-5 rounded-full"
              />
              <UIcon
                v-else
                name="i-lucide-user-round"
                class="size-4"
              />
              {{ persona.displayName }}
            </ULink>
          </template>
        </Account>
      </template>

      <template
        v-if="$slots.actions"
        #actions
      >
        <slot name="actions" />
      </template>

      <template v-if="loading && !matches.length">
        <USkeleton
          v-for="index in 4"
          :key="index"
          class="h-[86px] rounded-lg bg-ink-950/55"
        />
      </template>
      <KpiTile
        v-for="tile in tiles"
        v-else
        :key="tile.key"
        :label="tile.label"
        :value="tile.value"
        :delta="tile.delta"
        :hint="hint"
        :series="tile.series"
        :reference="tile.reference"
      />
    </PageHero>
        <slot name="strip" />
      </div>
      <slot name="lead" />
    </div>

    <div
      class="grid grid-cols-1"
      :class="$slots.lead
        ? 'gap-3 md:grid-cols-[minmax(0,1fr)_17.5rem] 2xl:grid-cols-[minmax(0,1fr)_22rem]'
        : 'items-start gap-4 lg:grid-cols-[minmax(0,1fr)_18rem]'"
    >
      <section class="flex min-w-0 flex-col gap-2">
        <slot name="history" />
      </section>
      <aside class="flex min-w-0 flex-col" :class="$slots.lead ? 'gap-3' : 'gap-4'">
        <slot name="aside" />
      </aside>
    </div>
  </div>
</template>
