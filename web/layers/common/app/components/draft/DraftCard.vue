<script setup lang="ts">
import { getPositionIconUrl } from '#shared/utils/ddragon'

/**
 * One pick of a draft, as the reference client draws it: the champion's tall
 * loading art, or the lane glyph on an empty slot. The card is the control;
 * its caller gives it a height, a name and a click.
 *
 * A ring in TrueMain's colour marks the pick the screen is about, a faint one
 * its lane opponent, so the duel reads as a pair rather than as a second
 * selection. The ring alone, no glow: decorative glows are withdrawn.
 * Keyboard focus is a neutral outline, never that ring: focus
 * handed back to a card must not read as a choice.
 *
 * Champion select and the matchup board draw the same card, so the two read as
 * one draft. The default slot draws over the art (a floor, a badge, a tag); the
 * `empty` slot under an empty slot's glyph.
 */
const props = withDefaults(defineProps<{
  /** Null for an empty slot. The art can be missing while the champion is known. */
  champion: { name: string, art: string | null } | null
  /** The lane glyph an empty slot shows. */
  lane?: string | null
  ring?: 'selected' | 'opponent' | 'target' | null
  /** Hovered, not locked in yet. */
  tentative?: boolean
}>(), { lane: null, ring: null, tentative: false })

const RINGS = {
  selected: 'ring-2 ring-primary',
  opponent: 'ring-2 ring-primary/35',
  target: 'ring-2 ring-accented',
  idle: 'ring-1 ring-white/5',
} as const

const ringClass = computed(() => RINGS[props.ring ?? 'idle'])
</script>

<template>
  <button
    type="button"
    class="group relative block w-full overflow-hidden rounded-lg outline-none focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-solid focus-visible:outline-white/50 bg-elevated transition-[box-shadow,opacity] enabled:cursor-pointer disabled:cursor-default"
    :class="ringClass"
    :title="champion?.name"
  >
    <template v-if="champion">
      <img
        v-if="champion.art"
        :key="champion.art"
        :src="champion.art"
        alt=""
        class="img-skeleton pointer-events-none absolute inset-0 size-full object-cover object-[50%_14%] transition"
        :class="tentative && 'opacity-55 grayscale'"
        decoding="async"
      >
    </template>

    <template v-else>
      <img
        v-if="lane"
        :src="getPositionIconUrl(lane)"
        alt=""
        class="absolute top-1/2 left-1/2 size-7 -translate-1/2 opacity-25"
      >
      <slot name="empty" />
    </template>

    <!-- The hover: a veil inside the card, since WebKit clips the ring of an element that takes a filter. -->
    <span class="pointer-events-none absolute inset-0 bg-white/3 opacity-0 transition-opacity group-enabled:group-hover:opacity-100" />

    <slot />
  </button>
</template>
