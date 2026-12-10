<script setup lang="ts">
import { FOCUSABLE_ICON_CLASS, focusableIcon } from '#common/utils/focusable-icon'
import { computed } from 'vue'
import type { StaticPerkData } from '#shared/types/static-data'

defineOptions({ inheritAttrs: false })

const props = withDefaults(defineProps<{
  perk?: StaticPerkData | null
  width?: number | string
  height?: number | string
  /** Native lazy-loading hint forwarded to the icon (`'lazy'` below the fold). */
  loading?: 'lazy' | 'eager'
  /** A keyboard stop whose focus opens the card (#2726). Off inside a link, a row or a tab. */
  focusable?: boolean
}>(), {
  perk: null,
  width: 36,
  height: 36,
  loading: undefined,
  focusable: false,
})

const hasPerk = computed(() => Boolean(props.perk))
</script>

<template>
  <GameTooltipLazyTooltip
    :disabled="!hasPerk"
    :ui="{ content: 'p-0 h-auto max-w-none bg-transparent ring-0 shadow-none text-default' }"
  >
    <SkeletonImage
      v-bind="{ ...$attrs, ...focusableIcon(focusable, perk?.name) }"
      :class="focusable ? FOCUSABLE_ICON_CLASS : undefined"
      :src="perk?.iconUrl"
      transparent
      :alt="perk?.name"
      :width="width"
      :height="height"
      :loading="loading"
    />
    <template
      v-if="perk"
      #content
    >
      <GameTooltipSurface>
        <GameTooltipPerkBody :perk="perk" />
      </GameTooltipSurface>
    </template>
  </GameTooltipLazyTooltip>
</template>
