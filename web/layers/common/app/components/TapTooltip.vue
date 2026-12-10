<script setup lang="ts">
import type { PopoverProps } from '@nuxt/ui'
import { keepOpenOnOwnTrigger } from '#common/utils/tap-card'

/**
 * A tooltip every reader can open (#2726): the pointer hovers it, keyboard focus
 * opens it and a tap on a touch screen toggles it. `UTooltip` only answers the
 * first two, so a phone never saw the precision a figure keeps in its tooltip
 * (a variation's win rate and games, #1469; a tile's reference patch).
 *
 * It is Nuxt UI's `UPopover` in hover mode with `enable-touch`: Reka's hover card
 * opens on pointer enter and on focus, closes on leave, blur, Escape or a tap
 * outside, and a touch `pointerup` on the trigger toggles it (`utils/tap-card.ts`
 * keeps that toggle from reopening on the second tap). Nothing is opened by hand.
 *
 * The trigger must be focusable for the keyboard half to work: a `<button>`, or
 * an element with `tabindex="0"` and an accessible name.
 */
const props = withDefaults(defineProps<{
  /** The tooltip's text, when the `content` slot is not used. */
  text?: string
  disabled?: boolean
  /** Placement. Above by default, like the game-entity cards (#1698). */
  content?: PopoverProps['content']
  /** Classes merged onto the floating surface. */
  contentClass?: string
}>(), {
  text: undefined,
  disabled: false,
  content: () => ({ side: 'top', sideOffset: 6 }),
  contentClass: undefined,
})

const contentProps = computed(() => ({ ...props.content, onPointerDownOutside: keepOpenOnOwnTrigger }))

// The tooltip's own look (Nuxt UI's `tooltip.content`), so a figure's detail
// reads the same as the tooltips it replaced.
const ui = computed(() => ({
  content: ['max-w-72 rounded-sm px-2.5 py-1 text-xs text-highlighted shadow-sm', props.contentClass].filter(Boolean).join(' '),
}))
</script>

<template>
  <slot v-if="disabled" />
  <UPopover
    v-else
    mode="hover"
    enable-touch
    :open-delay="150"
    :close-delay="0"
    :content="contentProps"
    :ui="ui"
  >
    <slot />
    <template #content>
      <slot name="content">
        {{ text }}
      </slot>
    </template>
  </UPopover>
</template>
