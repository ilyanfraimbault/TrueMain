<script setup lang="ts">
// A titled panel of the selected player's breakdown (Build tab): laning, per-minute
// stats, build order, skill order — one section each, parted by space, under the same
// title.
defineProps<{
  title: string
  icon?: string
}>()
</script>

<template>
  <div class="px-1 py-2">
    <p class="mb-2 flex items-center gap-1.5 section-title">
      <UIcon v-if="icon" :name="icon" class="size-3.5 text-dimmed" />
      {{ title }}
    </p>
    <slot />
  </div>
</template>
