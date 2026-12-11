<script setup lang="ts">
import { FOCUSABLE_ICON_CLASS, focusableIcon } from '#common/utils/focusable-icon'

/**
 * A game entity's icon with its hover card: the shell the item, rune, rune tree,
 * summoner-spell and champion-spell icons share. The entity's card goes in the
 * `body` slot; without one the tooltip stays shut and the icon is a picture.
 *
 * The trigger is the same `SkeletonImage` whatever the state, so a missing icon
 * draws its `fallback` label in place rather than swapping elements: Reka only
 * reads the trigger node at mount, and a swapped one leaves the tooltip unable
 * to close on pointer exit.
 */
defineOptions({ inheritAttrs: false })

withDefaults(defineProps<{
  /** The entity's name: the icon's `alt`, and what a focusable icon is announced as. */
  name?: string | null
  iconUrl?: string | null
  width?: number | string
  height?: number | string
  /** Native lazy-loading hint forwarded to the icon (`'lazy'` below the fold). */
  loading?: 'lazy' | 'eager'
  /** A keyboard stop whose focus opens the card (#2726). Off inside a link, a row or a tab. */
  focusable?: boolean
  /** A picture with transparent pixels (a rune) — see `SkeletonImage`. */
  transparent?: boolean
  /** Label drawn when there is no icon URL — see `SkeletonImage`. */
  fallback?: string
  /** See `SkeletonImage`'s `pending`. */
  pending?: boolean
  /** See `SkeletonImage`'s `settled`. */
  settled?: boolean
}>(), {
  name: undefined,
  iconUrl: undefined,
  width: 36,
  height: 36,
  loading: undefined,
  fallback: undefined,
})

defineSlots<{ body?: () => unknown }>()
</script>

<template>
  <GameTooltipLazyTooltip
    :disabled="!$slots.body"
    :ui="{ content: 'p-0 h-auto max-w-none bg-transparent ring-0 shadow-none text-default' }"
  >
    <SkeletonImage
      v-bind="{ ...$attrs, ...focusableIcon(focusable, name ?? undefined) }"
      :class="focusable ? FOCUSABLE_ICON_CLASS : undefined"
      :src="iconUrl"
      :transparent="transparent"
      :alt="name ?? undefined"
      :fallback="fallback"
      :pending="pending"
      :settled="settled"
      :width="width"
      :height="height"
      :loading="loading"
    />
    <template
      v-if="$slots.body"
      #content
    >
      <GameTooltipSurface>
        <slot name="body" />
      </GameTooltipSurface>
    </template>
  </GameTooltipLazyTooltip>
</template>
