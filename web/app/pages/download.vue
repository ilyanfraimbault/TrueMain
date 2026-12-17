<script setup lang="ts">
import type { DesktopRelease } from '#shared/types/desktop'

// The desktop companion's landing page: one section
// per moment of a game — champion select (its drawn scene, then the capture of the
// real app), in game, recordings — each with the app's UI drawn live
// (`components/desktop/landing/*`), then the download and the questions. Plain
// titles and the site's own cards, like the home page, and as little
// copy as possible: one short line per section, titles alone on the cards.
useSeoMeta({
  title: 'TrueMain desktop app (beta)',
  description:
    'The TrueMain companion for League of Legends: picks from your own pool in champion select, the rune page in one click, an overlay with win probability, your pace, your build path and the objective timers, and your games recorded to cut your best plays. For macOS and Windows.',
})

const { data: release, status, error } = await useApiRead(
  (apiFetch, signal) => apiFetch<DesktopRelease | null>('/desktop/release', { signal }),
  { key: () => 'desktop-release', server: true, lazy: false },
)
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

// The installers card's subtitle: which build they are, and on preprod which data it reads.
const versionLine = computed(() => (release.value
  ? `Version ${release.value.version}${release.value.channel === 'beta' ? ' · test build reading this preprod\'s data' : ''}`
  : undefined))

const DRAFT_POINTS = [
  { icon: 'i-lucide-list-ordered', title: 'Picks from your pool' },
  { icon: 'i-lucide-git-branch', title: 'Your own builds' },
  { icon: 'i-lucide-lock', title: 'Hover and lock from the app' },
  { icon: 'i-lucide-download', title: 'Runes and items in one click' },
] as const

const MORE = [
  { icon: 'i-lucide-trending-up', title: 'Your LP, game by game' },
  { icon: 'i-lucide-calendar-check', title: 'Today at a glance' },
  { icon: 'i-lucide-crown', title: 'Every game scored' },
  { icon: 'i-lucide-chart-spline', title: 'Match timelines' },
  { icon: 'i-lucide-scan-eye', title: 'The lobby, scouted' },
  { icon: 'i-lucide-layout-list', title: 'The site, inside' },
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
          <p class="mt-5 text-base text-muted sm:text-lg">
            Picks, overlay and recordings for League of Legends.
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
    </section>

    <div ref="scenes">
      <DesktopLandingSection id="champion-select" title="Champion select" lead="Picks from your pool, ranked against the draft.">
        <figure>
          <DesktopLandingDraftDemo :patch="patch" aria-hidden="true" />
        </figure>
        <ul class="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <li v-for="point in DRAFT_POINTS" :key="point.title">
            <UCard class="h-full">
              <h3 class="flex items-center gap-2 text-sm font-medium text-highlighted">
                <UIcon :name="point.icon" class="size-4 shrink-0 text-muted" />
                {{ point.title }}
              </h3>
            </UCard>
          </li>
        </ul>

        <!-- The real app, its build on screen once the pick is in: a capture over live API answers. -->
        <figure class="landing-shot mt-10 sm:mt-14">
          <SkeletonPicture
            src="/desktop/champion-select.webp"
            :width="1180"
            :height="760"
            alt="The TrueMain app during champion select: both teams with their tiers, the lane duel, and the build for Ahri against the draft."
            class="rounded-xl ring-1 ring-white/15"
          />
        </figure>
      </DesktopLandingSection>

      <DesktopLandingSection id="in-game" title="In game" lead="Light panels over the game. Nothing injected.">
        <DesktopLandingInGame :patch="patch" :items="items ?? null" />
      </DesktopLandingSection>

      <DesktopLandingSection id="recordings" title="Recordings" lead="Every game recorded. Mark a play, cut a clip.">
        <figure>
          <DesktopLandingRecapDemo :patch="patch" aria-hidden="true" />
        </figure>
      </DesktopLandingSection>
    </div>

    <section class="pt-24 sm:pt-32" aria-labelledby="between-title">
      <h2 id="between-title" class="text-2xl font-semibold tracking-tight text-highlighted sm:text-3xl">
        Between games
      </h2>
      <ul class="mt-8 grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <li v-for="entry in MORE" :key="entry.title">
          <UCard class="h-full">
            <h3 class="flex items-center gap-2 text-sm font-medium text-highlighted">
              <UIcon :name="entry.icon" class="size-4 shrink-0 text-muted" />
              {{ entry.title }}
            </h3>
          </UCard>
        </li>
      </ul>
    </section>

    <section id="download" class="scroll-mt-24 pt-24 sm:pt-32" aria-labelledby="download-title">
      <h2 id="download-title" class="text-2xl font-semibold tracking-tight text-highlighted sm:text-3xl">
        Download
      </h2>
      <p class="mt-3 text-base text-muted">
        Free, for macOS and Windows. Needs the League client on the same computer.
      </p>

      <div class="mt-8 grid gap-3">
        <SectionCard title="Installers" :subtitle="versionLine">
          <DesktopLandingPlatformRows :release="release" :platform="platform" />
        </SectionCard>
        <SectionCard title="Opening it the first time" subtitle="The beta is not signed yet: your computer asks once.">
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
.landing-shot {
  animation: landing-shot-rise 900ms cubic-bezier(0.2, 0, 0, 1) both;
}

@keyframes landing-shot-rise {
  from { opacity: 0.4; translate: 0 24px; }
}

@media (prefers-reduced-motion: reduce) {
  .landing-shot { animation: none; }
}
</style>
