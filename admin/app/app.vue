<script setup lang="ts">
// The page colour, `ink-950` (`--ui-bg`): the portal is dark-only.
const THEME_COLOR = '#0b0b0d'

useHead({
  meta: [
    { charset: 'utf-8' },
    { name: 'viewport', content: 'width=device-width, initial-scale=1' },
    { key: 'theme-color', name: 'theme-color', content: THEME_COLOR },
  ],
  // Keyed so the health pages' verdict variant (`useVerdictTitle`) replaces it.
  link: [{ key: 'icon', rel: 'icon', href: DEFAULT_FAVICON }],
  htmlAttrs: {
    lang: 'en',
  },
})

// One title per page and per tab, named from the sidebar's own table.
const route = useRoute()
useHead({
  titleTemplate,
  title: computed(() => pageTitle(route.path, route.query)),
})

useSeoMeta({
  description: 'Operations dashboard for the TrueMain platform.',
})
</script>

<template>
  <UApp>
    <NuxtLoadingIndicator />

    <NuxtLayout>
      <NuxtPage />
    </NuxtLayout>
  </UApp>
</template>
