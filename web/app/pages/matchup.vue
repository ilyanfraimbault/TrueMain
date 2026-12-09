<script setup lang="ts">
// The page itself is shared with the desktop app (`layers/common`); only the
// head is the site's — and the guard below, since only the site has shareable
// URLs: a slug in `?champion=` / `?opponent=` becomes the id the page reads
// (`utils/matchup-query.ts`, #2723).
definePageMeta({
  middleware: (to) => {
    const query = matchupQueryWithIds(to.query, useChampionSlugs().slugs.value)
    if (query) return navigateTo({ path: to.path, query, hash: to.hash }, { replace: true })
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
