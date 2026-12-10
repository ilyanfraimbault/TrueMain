<script setup lang="ts">
import { FOCUSABLE_ICON_CLASS, focusableIcon } from '#common/utils/focusable-icon'
import { computed } from 'vue'
import type { StaticPerkStyleData } from '#shared/types/static-data'

defineOptions({ inheritAttrs: false })

const props = withDefaults(defineProps<{
  style?: StaticPerkStyleData | null
  width?: number | string
  height?: number | string
  /** Native lazy-loading hint forwarded to the icon (`'lazy'` below the fold). */
  loading?: 'lazy' | 'eager'
  /** A keyboard stop whose focus opens the card (#2726). Off inside a link, a row or a tab. */
  focusable?: boolean
}>(), {
  style: null,
  width: 36,
  height: 36,
  loading: undefined,
  focusable: false,
})

const hasStyle = computed(() => Boolean(props.style))
</script>

<template>
  <GameTooltipLazyTooltip
    :disabled="!hasStyle"
    :ui="{ content: 'p-0 h-auto max-w-none bg-transparent ring-0 shadow-none text-default' }"
  >
    <SkeletonImage
      v-bind="{ ...$attrs, ...focusableIcon(focusable, style?.name) }"
      :class="focusable ? FOCUSABLE_ICON_CLASS : undefined"
      :src="style?.iconUrl"
      transparent
      :alt="style?.name"
      :width="width"
      :height="height"
      :loading="loading"
    />
    <template
      v-if="style"
      #content
    >
      <GameTooltipSurface>
        <GameTooltipPerkStyleBody :perk-style="style" />
      </GameTooltipSurface>
    </template>
  </GameTooltipLazyTooltip>
</template>
