<script setup lang="ts">
import type { PopoverProps } from '@nuxt/ui'

/**
 * A game-entity card (item, rune, spell) that only exists once someone reaches
 * for its icon (#1585): hovered, focused or tapped (#2726).
 *
 * A champion page renders a few hundred item, rune and spell icons, and every
 * card is a Reka root, trigger and context with Nuxt UI's prop and class
 * machinery on top — measured, that per-icon machinery was a large share of the
 * page's main-thread work, for cards nobody opens. Until then the icon renders
 * bare; the first `mouseover`, `focusin` or touch `pointerup` mounts the real
 * card around it.
 *
 * The card is Nuxt UI's `UPopover` in hover mode with `enable-touch` (the same
 * as `TapTooltip`): it opens on pointer enter and on focus, and a tap toggles it.
 * It used to be a `UTooltip`, which a phone could not open at all.
 *
 * Why this does not break "a tooltip trigger keeps the same DOM element"
 * (decisions/web-frontend-rules.md): Reka takes its trigger when the card mounts,
 * and here it mounts once, on the element it keeps for good. How each way in
 * then opens it:
 * - the pointer: Reka opens on `pointerenter`, which the browser sends to the new
 *   trigger on the pointer's next move, with the usual delay. Nothing is opened
 *   by hand, so a fast sweep across a row of icons cannot leave one stuck open.
 * - the keyboard: arming replaces the focused element, so focus is handed to the
 *   new trigger, whose `focus` opens the card — unless focus moved on meanwhile.
 * - a tap: the tap that armed it is over before the card mounts, so the card is
 *   opened once, here; the trigger's own tap toggling takes over from there. The
 *   mouse events a browser emulates after a tap are ignored, or they would arm
 *   it as a hover.
 *
 * Arming does re-create the icon, though: Vue cannot move the slot from the bare
 * wrapper to the trigger, so the icon's `<img>` is replaced. The `ICON_REMOUNT_KEY`
 * it provides lets `SkeletonImage` draw the new one at once rather than load it
 * again, which blinked the icon out and back. Arming waits for the picture to be
 * warm first, or the new `<img>` has none for its first frames
 * (utils/icon-repaint.ts).
 */
import { ICON_REMOUNT_KEY, warmIconPicture } from '#common/utils/icon-repaint'
import { keepOpenOnOwnTrigger } from '#common/utils/tap-card'

defineOptions({ inheritAttrs: false })

// Above by default (#1698): Nuxt UI prefers below, and Reka flips a card that does
// not fit, so a tall card opened below or above depending on the scroll position.
// Reka still flips this one below when the icon sits at the top edge.
const props = withDefaults(defineProps<{
  disabled?: boolean
  content?: PopoverProps['content']
}>(), {
  disabled: false,
  content: () => ({ side: 'top', sideOffset: 8, collisionPadding: 8 }),
})

// Armed on any reach, even while `disabled`: the icon's data (item, rune and spell
// maps) can land after the pointer arrived, and a pointer resting on the icon sends
// no second `mouseover`. Once armed, the card opens on the next entry, focus or tap
// after the data is there; until then it refuses to open, rather than float an
// empty box.
const armed = ref(false)
provide(ICON_REMOUNT_KEY, readonly(armed))

const contentProps = computed(() => ({ ...props.content, onPointerDownOutside: keepOpenOnOwnTrigger }))

const open = ref(false)
function setOpen(value: boolean) {
  open.value = value && !props.disabled
}

const host = ref<HTMLElement | null>(null)

// Held for the life of the card: the browser only keeps the picture in memory
// while something uses it, and the re-created icon must find it there.
let warmPicture: HTMLImageElement | null = null
let arming = false
// Whether the last press was a finger or a pen: a tap is followed by emulated
// mouse events (`mouseover`, then the focus a press gives), which are not a hover.
let touching = false

async function arm(event: Event, way: 'hover' | 'focus' | 'tap') {
  if (arming) return
  arming = true
  const reached = event.target
  warmPicture = warmIconPicture((event.currentTarget as Element).querySelector('img'))
  // A picture that fails to decode only costs the warm start, never the card.
  if (warmPicture) await warmPicture.decode().catch(() => {})
  const refocus = way === 'focus' && document.activeElement === reached
  armed.value = true
  if (way === 'tap') setOpen(true)
  if (!refocus) return
  await nextTick()
  host.value?.querySelector<HTMLElement>('[tabindex], button')?.focus()
}

function onPointerDown(event: PointerEvent) {
  touching = event.pointerType !== 'mouse'
}
function onPointerUp(event: PointerEvent) {
  if (event.pointerType !== 'mouse') void arm(event, 'tap')
}
function onMouseOver(event: MouseEvent) {
  if (!touching) void arm(event, 'hover')
}
function onFocusIn(event: FocusEvent) {
  if (!touching) void arm(event, 'focus')
}
</script>

<template>
  <!-- `display: contents`: the wrapper generates no box, so the icon lays out the
       same armed or not. It stays for the component's life, so its listeners and
       the focus hand-over outlive the swap; the events bubble from the icon,
       which is the interactive element (`focusable`), not this box-less span. -->
  <!-- eslint-disable-next-line vuejs-accessibility/no-static-element-interactions -->
  <span
    ref="host"
    class="contents"
    @pointerdown="onPointerDown"
    @pointerup="onPointerUp"
    @mouseover="onMouseOver"
    @focusin="onFocusIn"
  >
    <UPopover
      v-if="armed"
      v-bind="$attrs"
      :open="open"
      mode="hover"
      enable-touch
      :open-delay="150"
      :close-delay="0"
      :content="contentProps"
      @update:open="setOpen"
    >
      <slot />
      <template
        v-if="$slots.content"
        #content
      >
        <slot name="content" />
      </template>
    </UPopover>
    <slot v-else />
  </span>
</template>
