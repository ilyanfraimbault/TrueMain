<script setup lang="ts">
import { MAIN_CONTENT_ID } from '~/utils/route-focus'

// The other names people search the site by (#2744): without them the brand
// only reads "TrueMain", and `truemain lol` is split into "true main" + "lol"
// with nothing on the page tying the two together. Merged by `@id` into the
// `WebSite` node nuxt-schema-org already emits from `site` in nuxt.config.
useSchemaOrg([
  defineWebSite({ alternateName: ['truemain.lol', 'TrueMain LoL'] }),
])
</script>

<template>
  <UApp :tooltip="{ delayDuration: 0 }">
    <NuxtRouteAnnouncer />
    <AppSkipLink />
    <AppHeader />
    <AppLoadingBar />

    <!-- `tabindex="-1"`: focusable by the skip link and after a navigation
         (#1616), never a tab stop. The focus ring is dropped because it would
         outline the whole page; the focus lands on the next Tab's target. -->
    <UMain
      :id="MAIN_CONTENT_ID"
      tabindex="-1"
      class="outline-none"
    >
      <NuxtPage />
    </UMain>

    <AppFooter />
  </UApp>
</template>
