<script setup lang="ts">
import type { ItemContextCard } from '#shared/utils/item-context'
import type { StaticItemData } from '#shared/types/static-data'

defineOptions({ inheritAttrs: false })

withDefaults(defineProps<{
  item?: StaticItemData | null
  /** Optional pickrate (0..1) — only set by BuildTree call sites; renders next to the item name. */
  pickRate?: number
  /**
   * The situational verdict for this item (#1451). Set by the build-tree and variation
   * call sites, which know which slot they are asking about; absent everywhere else, and
   * the card then renders exactly as it did before.
   */
  context?: ItemContextCard
}>(), {
  item: null,
  pickRate: undefined,
  context: undefined,
})
</script>

<template>
  <GameTooltipIcon v-bind="$attrs" :name="item?.name" :icon-url="item?.iconUrl">
    <template v-if="item" #body>
      <GameTooltipItemBody :item="item" :pick-rate="pickRate" :context="context" />
    </template>
  </GameTooltipIcon>
</template>
