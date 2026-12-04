<script setup lang="ts">
import type { ChampionStaticListItem } from '#shared/types/static-data'
import { championLoadingUrlFromIcon, getPositionIconUrl } from '#shared/utils/ddragon'

/**
 * One pick of the matchup board, drawn the way the desktop app's champion
 * select draws it (`DraftCard`): the champion's tall loading art, its floor
 * darkened. The card *is* the control: a click opens the champion search for
 * its slot.
 *
 * Only the matchup's two cards carry a mark, both decided by the role picked in
 * the centre: a ring in TrueMain's colour and a "You" tag on the player's own,
 * a faint ring and an "Opponent" tag on the role opponent's. Every other card
 * is a draft slot that only refines the sample, and stays plain — its keyboard
 * focus is drawn in a neutral outline so it is never mistaken for the player's
 * ring once the search closes and hands focus back.
 *
 * The art names a filled card, the lane glyph an empty one, and the slot's name
 * lives in its `aria-label`.
 */
const props = withDefaults(defineProps<{
  champion: ChampionStaticListItem | null
  lane: string
  /** The player's own pick, or the role opponent: the matchup itself. */
  mark?: 'you' | 'opponent' | null
  /** The slot's accessible name, e.g. "Ally jungle". */
  label: string
}>(), { mark: null })

defineEmits<{ click: [] }>()

const loadingArt = useCanonicalLoadingArt()
const art = computed(() => loadingArt(championLoadingUrlFromIcon(props.champion?.iconUrl)))

const ring = computed(() => {
  if (props.mark === 'you') return 'ring-2 ring-primary'
  if (props.mark === 'opponent') return 'ring-2 ring-primary/30'
  return 'ring-1 ring-default hover:ring-accented'
})

const tag = computed(() => {
  if (props.mark === 'you') return 'You'
  if (props.mark === 'opponent') return 'Opponent'
  return null
})
</script>

<template>
  <button
    type="button"
    class="group relative block aspect-[308/560] w-full cursor-pointer overflow-hidden rounded-lg bg-elevated/50 outline-none transition-[box-shadow,background-color] hover:bg-elevated focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-white/50"
    :class="ring"
    :aria-label="champion ? `${label} — ${champion.name}` : `${label} — pick a champion`"
    :title="champion?.name"
    @click="$emit('click')"
  >
    <template v-if="champion">
      <img
        v-if="art"
        :key="art"
        :src="art"
        alt=""
        class="img-skeleton absolute inset-0 size-full object-cover object-[50%_14%] transition-transform duration-300 group-hover:scale-[1.03]"
        decoding="async"
      >
      <span
        v-if="tag"
        class="pointer-events-none absolute inset-0 bg-gradient-to-t from-ink-950/80 to-transparent to-35%"
      />
    </template>

    <img
      v-else
      :src="getPositionIconUrl(lane)"
      alt=""
      class="absolute top-1/2 left-1/2 size-6 -translate-1/2 opacity-20 grayscale transition-opacity group-hover:opacity-40 sm:size-7"
    >

    <span
      v-if="tag"
      class="absolute inset-x-0 bottom-2.5 text-center text-[9px] font-semibold tracking-wider uppercase sm:text-[10px] sm:tracking-widest"
      :class="mark === 'you' ? 'text-primary' : 'text-muted'"
    >{{ tag }}</span>
  </button>
</template>
