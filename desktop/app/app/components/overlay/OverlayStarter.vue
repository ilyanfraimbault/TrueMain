<script setup lang="ts">
import type { StaticItemData } from '#shared/types/static-data'

/**
 * The starter basket on the overlay's build path, until one is bought: every
 * item to buy as its own icon, as many times as it is bought, and the gold
 * still to earn. Icons alone, since the names of a basket do not fit the panel's width.
 */
const props = defineProps<{ itemIds: number[], statics: Record<number, StaticItemData>, missing: number }>()

/** What the basket is about first, its potions after: the read lists them in no useful order. */
const basket = computed(() => {
  const consumable = (itemId: number) => props.statics[itemId]?.tags?.includes('Consumable') ?? false
  return [...props.itemIds].sort((a, b) => Number(consumable(a)) - Number(consumable(b)))
})
</script>

<template>
  <div class="space-y-1.5">
    <p class="flex items-center gap-1 text-2xs font-medium text-dimmed">
      <AppMark class="size-2.5" />
      Starter
      <span v-if="missing === 0" class="ml-auto flex items-center gap-0.5 text-stat-gold">
        <UIcon name="i-lucide-circle-check" class="size-3" />
        Can buy now
      </span>
      <span v-else class="ml-auto tabular-nums text-muted">
        <span class="text-stat-gold">{{ missing }}</span> to go
      </span>
    </p>
    <!-- Six icons, a kit's largest starter, fit on one line of the panel. -->
    <ul class="flex flex-wrap gap-1.5" aria-label="Starter items">
      <li v-for="(itemId, index) in basket" :key="`${itemId}-${index}`">
        <GameTooltipItemIcon :item="statics[itemId] ?? null" :width="28" :height="28" class="size-7 rounded-md ring-1 ring-primary/60" />
      </li>
    </ul>
  </div>
</template>
