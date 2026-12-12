<script setup lang="ts">
/**
 * A write into the League client from the corner of what it writes — a rune
 * page, an item set, a kit's spells (#1678, #1908, #2185): a small icon whose
 * label lives in its tooltip, a check for a moment once it went through; the
 * toast says how it went (`useClientAction`).
 */
withDefaults(defineProps<{
  label: string
  pending: boolean
  done?: boolean
  side?: 'left' | 'right'
}>(), { done: false, side: 'left' })

defineEmits<{ click: [] }>()
</script>

<template>
  <UTooltip :text="done ? 'Imported' : label" :content="{ side }">
    <UButton
      size="xs"
      color="neutral"
      variant="ghost"
      square
      :icon="done ? 'i-lucide-check' : 'i-lucide-download'"
      :loading="pending"
      :aria-label="label"
      class="text-dimmed hover:text-highlighted"
      @click="$emit('click')"
    />
  </UTooltip>
</template>
