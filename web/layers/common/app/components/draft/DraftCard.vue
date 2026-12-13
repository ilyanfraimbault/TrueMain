<script setup lang="ts">
import { getPositionIconUrl } from '#shared/utils/ddragon'

/**
 * One pick of a draft, as the reference client draws it: the champion's tall
 * loading art, or the lane glyph on an empty slot. The card is the control;
 * its caller gives it a height, a name and a click.
 *
 * A ring in TrueMain's colour marks the pick the screen is about, a faint one
 * its lane opponent, so the duel reads as a pair rather than as a second
 * selection. Keyboard focus is a neutral outline, never that ring: focus
 * handed back to a card must not read as a choice.
 *
 * `select` is the app's live champion select, where the selected card glows;
 * `board` is a slot waiting to be picked, its floor and ring answering the
 * pointer. The default slot draws over the art (a floor, a badge, a tag); the
 * `empty` slot under an empty slot's glyph.
 */
const props = withDefaults(defineProps<{
  /** Null for an empty slot. The art can be missing while the champion is known. */
  champion: { name: string, art: string | null } | null
  /** The lane glyph an empty slot shows. */
  lane?: string | null
  ring?: 'selected' | 'opponent' | 'target' | null
  /** The hairline of the side the pick belongs to. */
  team?: 'ally' | 'enemy' | null
  /** Hovered, not locked in yet. */
  tentative?: boolean
  variant?: 'select' | 'board'
}>(), { lane: null, ring: null, team: null, tentative: false, variant: 'select' })

const SURFACES = {
  select: {
    root: 'bg-elevated transition-[box-shadow,opacity,filter] enabled:cursor-pointer enabled:hover:brightness-110 disabled:cursor-default',
    selected: 'ring-2 ring-primary shadow-[0_0_20px_-8px_var(--color-rosegold-400)]',
    opponent: 'ring-2 ring-primary/35',
    idle: 'ring-1 ring-white/5',
    glyph: 'size-7 opacity-25',
  },
  board: {
    root: 'cursor-pointer bg-elevated/50 transition-[box-shadow,background-color] hover:bg-elevated',
    selected: 'ring-2 ring-primary',
    opponent: 'ring-2 ring-primary/30',
    idle: 'ring-1 ring-default hover:ring-accented',
    glyph: 'size-6 opacity-20 grayscale transition-opacity group-hover:opacity-40 sm:size-7',
  },
} as const

const surface = computed(() => SURFACES[props.variant])

const ringClass = computed(() => {
  if (props.ring === 'target') return 'ring-2 ring-accented'
  return surface.value[props.ring ?? 'idle']
})
</script>

<template>
  <button
    type="button"
    class="group relative block w-full overflow-hidden rounded-lg outline-none focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-solid focus-visible:outline-white/50"
    :class="[surface.root, ringClass]"
    :title="champion?.name"
  >
    <span
      v-if="team"
      class="absolute inset-x-0 top-0 z-10 h-0.5"
      :class="team === 'ally' ? 'bg-ally/70' : 'bg-enemy/70'"
    />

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
        class="absolute top-1/2 left-1/2 -translate-1/2"
        :class="surface.glyph"
      >
      <slot name="empty" />
    </template>

    <slot />
  </button>
</template>
