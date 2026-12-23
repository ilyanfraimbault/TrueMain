<script setup lang="ts">
import type { StaticPerkStyleData } from '#shared/types/static-data'

defineOptions({ inheritAttrs: false })

withDefaults(defineProps<{ style?: StaticPerkStyleData | null }>(), { style: null })
</script>

<template>
  <GameTooltipIcon v-bind="$attrs" :name="style?.name" :icon-url="style?.iconUrl" transparent>
    <template v-if="style" #body>
      <GameTooltipPerkStyleBody :perk-style="style" />
    </template>
  </GameTooltipIcon>
</template>
