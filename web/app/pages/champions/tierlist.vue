<script setup lang="ts">
// The page itself is shared with the desktop app (`layers/common`); only the
// head is the site's.
useSeoMeta({
  title: 'Champion Tier List',
  description: 'Champion tier list for the current patch: champions ranked per lane by how often they are played and banned, then by win rate.',
})

useSchemaOrg([
  defineWebPage({ name: 'Champion Tier List' }),
])
</script>

<template>
  <PageTierList />
</template>
