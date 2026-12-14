<script setup lang="ts">
import type { NuxtError } from '#app'
import { MAIN_CONTENT_ID } from '~/utils/route-focus'
import { describeHttpStatus } from '#common/utils/errors'
import { closeChampionSlugs } from '#shared/utils/champion-suggest'
import { championDisplayName } from '#shared/utils/champion-name'

const props = defineProps<{ error: NuxtError }>()

/**
 * The heading is derived from the status and nothing else — the error's own
 * `statusMessage` never reaches the page. Nuxt writes the *path* into it for a
 * 404 ("Page not found: /definitely-not-a-route"), and a failure proxied from
 * the backend can put its technical detail there; either one is a raw string
 * set as an `<h1>`. The status code carries every distinction the page needs,
 * including the route guard's own 404-vs-503 split (`utils/champion-route.ts`).
 * The one exception is the guard's unknown champion, whose slug it hands over
 * in `data` — a segment that already matched the champion route's shape.
 */
const HEADINGS: Record<number, string> = {
  404: 'Page not found',
  410: 'This page is gone',
  429: 'Too many requests',
  503: 'Temporarily unavailable',
}

// `NuxtError.statusCode` is optional in the type even though Nuxt always fills
// it — a thrown non-NuxtError reaches here as `{ message }` alone.
const status = computed(() => props.error.statusCode ?? 500)

// The route guard's 404 for a slug that names no champion. Its `data`
// has crossed the SSR payload, so it is read defensively.
const championSlug = computed(() => {
  if (status.value !== 404) return null
  const data = props.error.data as { championSlug?: unknown } | undefined
  return typeof data?.championSlug === 'string' && data.championSlug ? data.championSlug : null
})

const displayed = computed(() => ({
  statusCode: status.value,
  statusMessage: championSlug.value
    ? `No champion called “${championSlug.value}”`
    : HEADINGS[status.value] ?? 'Something went wrong',
  // Same line every inline fetch error in the app reads.
  message: championSlug.value
    ? 'Check the spelling, or search for the champion you meant.'
    : describeHttpStatus(status.value),
}))

// The tab reads the heading plus the site's name — never Nuxt's default
// `404 - Page not found: /the-path`, which echoes the raw URL. Spelled out
// rather than left to the `%s · TrueMain` template: seo-utils drops that
// template while an error is shown.
const site = useSiteConfig()
useSeoMeta({
  title: () => `${displayed.value.statusMessage} · ${site.name}`,
  robots: 'noindex',
})

// A typo or an old shared link is the common way to an unknown champion: offer
// up to three close slugs, named from the static list once it is in. They are
// plain links — Nuxt clears the error on a client-side navigation.
const { slugs, pathFor } = useChampionSlugs()
const { data: staticList } = useChampionStaticList()
const suggestions = computed(() => {
  if (!championSlug.value) return []
  return closeChampionSlugs(championSlug.value, slugs.value).map(({ championId }) => ({
    championId,
    to: pathFor(championId),
    label: championDisplayName(championId, staticList.value?.find(entry => entry.championId === championId) ?? null),
  }))
})
</script>

<template>
  <!--
    The page surface of the error vocabulary: the route itself cannot
    exist or cannot render (404, 503, a fatal SSR throw). It renders in the
    site's own chrome — header, footer, skip link — because the visitor has not
    left the site.
  -->
  <UApp>
    <NuxtRouteAnnouncer />
    <AppSkipLink />
    <AppHeader />

    <!-- A missing page is a lookup that came back empty, not an alarm: the
         search icon for a 404, the triangle for everything else. It keeps
         the site's gutter (`UContainer`'s padding) and a page heading's
         size (`PageHeader`'s `<h1>`), not `UError`'s poster-sized one. -->
    <UError
      :id="MAIN_CONTENT_ID"
      tabindex="-1"
      class="outline-none"
      :icon="status === 404 ? 'i-lucide-search-x' : 'i-lucide-triangle-alert'"
      :error="displayed"
      :clear="{ label: 'Go back home' }"
      :ui="{
        root: 'px-4 sm:px-6 lg:px-8',
        statusMessage: 'text-2xl font-semibold tracking-tight sm:text-3xl',
      }"
    >
      <template
        v-if="championSlug"
        #links
      >
        <div class="flex w-full max-w-md flex-col items-center gap-6">
          <AppSearch
            variant="field"
            size="lg"
            class="w-full"
          />
          <div
            v-if="suggestions.length > 0"
            class="flex flex-col items-center gap-2"
          >
            <p class="stat-label">
              Did you mean
            </p>
            <div class="flex flex-wrap justify-center gap-2">
              <UButton
                v-for="suggestion in suggestions"
                :key="suggestion.championId"
                :label="suggestion.label"
                color="neutral"
                variant="subtle"
                :to="suggestion.to"
              />
            </div>
          </div>
          <div class="flex flex-wrap justify-center gap-3">
            <UButton
              label="Browse champions"
              icon="i-lucide-layout-grid"
              size="lg"
              to="/champions"
            />
            <UButton
              label="Home"
              size="lg"
              color="neutral"
              variant="outline"
              to="/"
            />
          </div>
        </div>
      </template>
    </UError>

    <AppFooter />
  </UApp>
</template>
