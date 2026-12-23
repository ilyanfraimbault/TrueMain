<script setup lang="ts">
import type { StaticChampionSpellData } from '#shared/types/static-data'

defineOptions({ inheritAttrs: false })

withDefaults(defineProps<{
  spell?: StaticChampionSpellData | null
  /** Fallback label shown when no icon URL is available (e.g. the slot key 'Q'). */
  fallbackLabel?: string
}>(), {
  spell: null,
  fallbackLabel: '',
})
</script>

<template>
  <GameTooltipIcon v-bind="$attrs" :name="spell?.name" :icon-url="spell?.iconUrl" :fallback="fallbackLabel || spell?.key || ''">
    <template v-if="spell" #body>
      <GameTooltipChampionSpellBody :spell="spell" />
    </template>
  </GameTooltipIcon>
</template>
