<script setup lang="ts">
import type { DesktopRelease } from '~~/shared/types/desktop'

// The desktop companion's landing page (#1719, #1725, #2072, #2707): one section
// per moment of a game — champion select, in game, recordings — each with the
// app's UI drawn live (`components/desktop/landing/*`) rather than a capture,
// then the download, the first launch and the questions. Plain titles and the
// site's own cards, like the home page (#2552): no eyebrows, no slogan, no glow.
useSeoMeta({
  title: 'TrueMain desktop app (beta)',
  description:
    'The TrueMain companion for League of Legends: picks from your own pool in champion select, the rune page in one click, an overlay with win probability, your pace, your build path, the objective timers and every lane\'s gold gap on the scoreboard, and your games recorded to cut your best plays. For macOS and Windows.',
})

const { data: release, status, error } = await useFetch<DesktopRelease | null>('/api/desktop/release')
const { platform, other, onPhone } = useDesktopPlatform()

// The drawn scenes' icons: the latest patch, and the item map
// only once a scene that needs it comes near — it is not above the fold.
const { data: versions } = useDDragonVersions()
const patch = computed(() => versions.value[0] ?? null)
const scenes = ref<HTMLElement | null>(null)
const nearScenes = useVisibleOnce(scenes, { rootMargin: '800px' })
const staticPatch = computed(() => (nearScenes.value ? patch.value : null))
const { data: items, execute: readItems } = useStaticItems(staticPatch, { immediate: false, unresolvedKeySegment: 'pending' })
// A key that changes does not start a fetch that was never run (`immediate: false`): start it once the patch is in.
const stopReading = watch(staticPatch, (value) => {
  if (!value) return
  readItems()
  queueMicrotask(() => stopReading())
}, { immediate: true })

// The installers card's subtitle: which build they are, and on preprod which data it reads (#1779).
const versionLine = computed(() => (release.value
  ? `Version ${release.value.version}${release.value.channel === 'beta' ? ' · test build reading this preprod\'s data' : ''}`
  : undefined))

const DRAFT_POINTS = [
  { icon: 'i-lucide-list-ordered', title: 'Picks from your pool', body: 'Your ten most-played champions on your lane, ranked as the draft fills, each with its reason: the matchup, a synergy, a safe blind.' },
  { icon: 'i-lucide-git-branch', title: 'Your own kit', body: 'Your build per champion and lane — a branching item tree, a rune page, two spells — imported on your click, then followed in game.' },
  { icon: 'i-lucide-hand', title: 'Hover, lock and ban from the app', body: 'Click a card to hover it, then lock it from the bar under it — on your click only. A ban always asks first, and nothing is ever locked, banned or accepted for you.' },
  { icon: 'i-lucide-download', title: 'Runes and item set in one click', body: 'The page and the build on screen go into the client as "TrueMain: <champion>", replaced in place — never one of your pages.' },
] as const

const MORE = [
  { icon: 'i-lucide-trending-up', title: 'Your rank, game by game', body: 'The LP curve, the LP each game moved and your Flex standing.' },
  { icon: 'i-lucide-calendar-check', title: 'Today, at a glance', body: 'Games, W–L, LP and time played since midnight.' },
  { icon: 'i-lucide-crown', title: 'Every game scored', body: 'A performance score on each game, MVP and ACE marked.' },
  { icon: 'i-lucide-chart-spline', title: 'The game\'s timeline', body: 'Gold, XP and CS curves for all ten, with the kills and objectives.' },
  { icon: 'i-lucide-clapperboard', title: 'Your latest clips', body: 'The last four you saved, on the dashboard.' },
  { icon: 'i-lucide-star', title: 'Favorites', body: 'Players, champions and clips you follow, in one place.' },
  { icon: 'i-lucide-scan-eye', title: 'The lobby, scouted', body: 'Each player\'s rank, role and form on their pick.' },
  { icon: 'i-lucide-layout-list', title: 'The site, inside', body: 'Tier list, champions and matchups, no browser.' },
  { icon: 'i-lucide-badge-check', title: 'True mains, marked', body: 'Who mains their champion, and their build.' },
] as const
</script>

<template>
  <div class="mx-auto max-w-6xl px-4 pb-24 md:px-6">
    <section class="pt-10 sm:pt-16">
      <div class="grid gap-8 lg:grid-cols-[minmax(0,1fr)_auto] lg:items-end">
        <div>
          <div class="flex items-center gap-4">
            <DesktopAppIcon class="size-12 sm:size-14" />
            <div class="flex flex-wrap items-center gap-x-3 gap-y-1">
              <h1 class="text-3xl font-semibold tracking-tight text-highlighted sm:text-4xl">
                TrueMain desktop app
              </h1>
              <UBadge color="primary" variant="subtle" label="Beta" />
            </div>
          </div>
          <p class="mt-5 max-w-2xl text-base leading-relaxed text-muted sm:text-lg">
            A companion for League of Legends that runs next to the client. It ranks the picks from your own pool in
            champion select, puts win probability, your pace, your build path and the objective timers over the game,
            and records your games so the plays worth keeping are a cut away.
          </p>
        </div>
        <DesktopLandingDownloadButtons
          :release="release"
          :pending="status === 'pending'"
          :failed="Boolean(error)"
          :platform="platform"
          :other="other"
          :on-phone="onPhone"
          class="lg:items-end lg:text-right"
        />
      </div>

      <!-- The app itself before the drawn scenes: a capture of the real UI over live API answers (#1725). -->
      <figure class="landing-hero-shot mt-10 sm:mt-14">
        <SkeletonPicture
          src="/desktop/champion-select.webp"
          :width="1180"
          :height="760"
          alt="The TrueMain app during champion select: both teams with their tiers, the lane duel, and the build for Ahri against the draft."
          class="rounded-xl ring-1 ring-white/15"
        />
      </figure>
    </section>

    <div ref="scenes">
      <DesktopLandingSection
        id="champion-select"
        title="Champion select"
        lead="Picks ranked from your own pool, the enemy lanes worked out, the build against the draft — and the rune page in the client before the clock runs out."
      >
        <figure>
          <DesktopLandingDraftDemo :patch="patch" aria-hidden="true" />
        </figure>
        <ul class="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <li v-for="point in DRAFT_POINTS" :key="point.title">
            <UCard class="h-full">
              <h3 class="flex items-center gap-2 text-sm font-semibold text-highlighted">
                <UIcon :name="point.icon" class="size-4 shrink-0 text-muted" />
                {{ point.title }}
              </h3>
              <p class="mt-1.5 text-sm leading-relaxed text-muted text-pretty">
                {{ point.body }}
              </p>
            </UCard>
          </li>
        </ul>
      </DesktopLandingSection>

      <DesktopLandingSection
        id="in-game"
        title="In game"
        lead="Small panels right on the game, drawn from its own live data in windows of their own that never take your keyboard. Nothing is injected and nothing reads the game's memory. Move them, resize them, or hide them all with one shortcut."
      >
        <DesktopLandingInGame :patch="patch" :items="items ?? null" />
      </DesktopLandingSection>

      <DesktopLandingSection
        id="recordings"
        title="Recordings"
        lead="Turn recording on and every game is captured with its kills, deaths, assists and objectives on the timeline, under the win-probability curve. Press the mark key in game to keep the thirty seconds before it, or drag across any other moment to cut a clip. Each is named from what it holds and kept as its own file, ready to publish on YouTube."
      >
        <figure>
          <DesktopLandingRecapDemo :patch="patch" aria-hidden="true" />
        </figure>
      </DesktopLandingSection>
    </div>

    <section class="pt-24 sm:pt-32">
      <h2 class="text-2xl font-semibold tracking-tight text-highlighted sm:text-3xl">
        Between games
      </h2>
      <p class="mt-3 max-w-2xl text-base leading-relaxed text-muted">
        The app opens on your own dashboard, and the site is inside it.
      </p>
      <ul class="mt-8 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <li v-for="entry in MORE" :key="entry.title">
          <UCard class="h-full">
            <h3 class="flex items-center gap-2 text-sm font-semibold text-highlighted">
              <UIcon :name="entry.icon" class="size-4 shrink-0 text-muted" />
              {{ entry.title }}
            </h3>
            <p class="mt-1.5 text-sm leading-relaxed text-muted text-pretty">
              {{ entry.body }}
            </p>
          </UCard>
        </li>
      </ul>
    </section>

    <section id="download" class="scroll-mt-24 pt-24 sm:pt-32" aria-labelledby="download-title">
      <h2 id="download-title" class="text-2xl font-semibold tracking-tight text-highlighted sm:text-3xl">
        Download
      </h2>
      <p class="mt-3 max-w-2xl text-base leading-relaxed text-muted">
        Free, for macOS and Windows. It updates itself when a new beta is out.
      </p>

      <div class="mt-8 grid gap-3 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <SectionCard title="Installers" :subtitle="versionLine">
          <DesktopLandingPlatformRows :release="release" :platform="platform" />
        </SectionCard>
        <SectionCard title="What it needs">
          <p class="text-sm leading-relaxed text-muted">
            The League of Legends client on the same computer — no account and no sign-in. The app reads your champion
            select, your rank and your recent games from the client — your games stay on your computer — and asks
            TrueMain for the picks and builds that fit the draft. It is a beta: expect rough edges while it grows.
          </p>
        </SectionCard>
        <SectionCard
          title="Opening it the first time"
          subtitle="The beta is not signed by Apple or Microsoft yet, so your computer asks once whether to trust it. After that it opens like any other app."
          class="lg:col-span-2"
        >
          <DesktopFirstLaunch :platform="platform" />
        </SectionCard>
      </div>
    </section>

    <section class="pt-24 sm:pt-32" aria-labelledby="questions-title">
      <h2 id="questions-title" class="text-2xl font-semibold tracking-tight text-highlighted sm:text-3xl">
        Questions
      </h2>
      <UCard class="mt-8" :ui="{ body: 'py-1 sm:py-1' }">
        <DesktopLandingFaq />
      </UCard>
    </section>
  </div>
</template>

<style scoped>
.landing-hero-shot {
  animation: landing-hero-rise 900ms cubic-bezier(0.2, 0, 0, 1) both;
}

@keyframes landing-hero-rise {
  from { opacity: 0.4; translate: 0 24px; }
}

@media (prefers-reduced-motion: reduce) {
  .landing-hero-shot { animation: none; }
}
</style>
