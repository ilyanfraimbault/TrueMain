<script setup lang="ts">
import type { LocationQueryRaw } from 'vue-router'

// The page itself is shared with the desktop app (`layers/common`); only the
// head is the site's — and the guard below, since only the site has shareable URLs.

// `?champion=ahri&opponent=zed` (#2723): internal links write ids, but a
// hand-written or shared link names the champion, and the page reads ids only,
// so it was silently ignored. Rewrite a known slug to its id; drop an unknown
// one, so the URL never claims a pick the board does not show.
definePageMeta({
  middleware: (to) => {
    const { resolveParam } = useChampionSlugs()
    const query: LocationQueryRaw = { ...to.query }
    let changed = false
    for (const key of ['champion', 'opponent']) {
      const value = query[key]
      if (typeof value !== 'string' || /^\d+$/.test(value)) continue
      const championId = resolveParam(value).championId
      // `undefined` drops the key: vue-router leaves it out of the URL.
      query[key] = championId ? String(championId) : undefined
      changed = true
    }
    if (changed) return navigateTo({ path: to.path, query, hash: to.hash }, { replace: true })
  },
})

useSeoMeta({
  title: 'Matchup',
  description:
    'Pick your champion and your role opponent — the recommended build rebuilds live from real '
    + 'games of that exact matchup, refined by the rest of the draft.',
})
</script>

<template>
  <PageMatchup />
</template>
