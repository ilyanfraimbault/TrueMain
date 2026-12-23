<script setup lang="ts">
import type { StaticPerkData } from '#shared/types/static-data'

defineOptions({ inheritAttrs: false })

withDefaults(defineProps<{ perk?: StaticPerkData | null }>(), { perk: null })
</script>

<template>
  <GameTooltipIcon v-bind="$attrs" :name="perk?.name" :icon-url="perk?.iconUrl" transparent>
    <template v-if="perk" #body>
      <GameTooltipPerkBody :perk="perk" />
    </template>
  </GameTooltipIcon>
</template>
