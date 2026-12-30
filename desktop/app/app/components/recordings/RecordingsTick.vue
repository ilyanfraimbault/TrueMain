<script setup lang="ts">
/** The box of a card or a row in selection mode. */
defineProps<{ selected?: boolean }>()
</script>

<template>
  <span
    class="flex size-5 shrink-0 items-center justify-center rounded-md border"
    :class="selected ? 'border-primary bg-primary text-inverted' : 'border-white/70 bg-black/50'"
  >
    <UIcon v-if="selected" name="i-lucide-check" class="size-3.5" />
  </span>
</template>
