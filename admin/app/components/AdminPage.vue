<script setup lang="ts">
// The frame every portal page shares: a dashboard panel whose navbar carries the
// sidebar toggle, the page's title and icon, and the refresh button. `#right` goes
// before the button, `#toolbar` under the navbar (filters, tabs), `#body` is the page.
//
// `onRefresh` is declared rather than emitted so the frame knows whether the page
// listens: a page without one (or a tab without its own fetch) shows no button.
defineProps<{
  id: string
  title: string
  icon: string
  refreshing?: boolean
  ui?: Record<string, string>
  onRefresh?: () => void
}>()
</script>

<template>
  <UDashboardPanel :id="id" :ui="ui">
    <template #header>
      <UDashboardNavbar :title="title" :icon="icon">
        <template #leading>
          <UDashboardSidebarCollapse />
        </template>
        <template #right>
          <slot name="right" />
          <UButton
            v-if="onRefresh"
            icon="i-lucide-refresh-cw"
            color="neutral"
            variant="ghost"
            :loading="refreshing"
            aria-label="Refresh"
            @click="onRefresh()"
          />
        </template>
      </UDashboardNavbar>
      <slot name="toolbar" />
    </template>

    <template #body>
      <slot name="body" />
    </template>
  </UDashboardPanel>
</template>
