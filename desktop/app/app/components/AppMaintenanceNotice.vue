<script setup lang="ts">
/**
 * Said over every page while TrueMain is being updated. Pages stay
 * open under it: what comes from the client or the disk still works, and the
 * reads of TrueMain wait and land by themselves (`useApi`).
 */
const { underway } = useMaintenance()
</script>

<template>
  <div role="status" class="shrink-0">
    <div v-if="underway" class="flex items-center justify-center gap-2 px-4 pb-3 text-sm">
      <span class="size-2 shrink-0 animate-tm-pulse rounded-full bg-primary motion-reduce:animate-none" aria-hidden="true" />
      <p class="text-muted">
        <span class="font-medium text-highlighted">TrueMain is being updated.</span>
        Its data comes back by itself, usually within a few minutes.
      </p>
    </div>
  </div>
</template>
