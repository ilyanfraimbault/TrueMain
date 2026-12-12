<script setup lang="ts">
import type { StaticSummonerSpellData } from '#shared/types/static-data'

defineOptions({ inheritAttrs: false })

withDefaults(defineProps<{
  spell?: StaticSummonerSpellData | null
  /** Optional fallback label rendered (and used as tooltip text) when no icon URL is available. */
  fallbackLabel?: string
}>(), {
  spell: null,
  fallbackLabel: '',
})
</script>

<template>
  <GameTooltipIcon v-bind="$attrs" :name="spell?.name" :icon-url="spell?.iconUrl" :fallback="fallbackLabel || spell?.name || ''">
    <template v-if="spell" #body>
      <GameTooltipSummonerSpellBody :spell="spell" />
    </template>
  </GameTooltipIcon>
</template>
