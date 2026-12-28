<script setup lang="ts">
/**
 * A performance score out of 100 as an arc around its figure, or around the
 * accolade in the default slot. The arc carries the colour — gold for a
 * standout, rose gold for a good game, a deep rose under it — and the figure stays
 * neutral. Decorative for assistive tech: the caller names the score, and
 * sizes the ring with a `size-*` class.
 */
const props = defineProps<{ score: number }>()

const BOX = 34
const STROKE = 2.5
const RADIUS = (BOX - STROKE) / 2
const LENGTH = 2 * Math.PI * RADIUS
const id = useId()
const share = computed(() => Math.min(1, Math.max(0, props.score / 100)))

const stops = computed<[string, string]>(() => {
  if (props.score >= 75) return ['var(--color-tier-s)', 'var(--color-gold)']
  if (props.score >= 60) return ['var(--color-rosegold-300)', 'var(--color-rosegold-500)']
  return ['var(--color-rosegold-700)', 'var(--color-rosegold-900)']
})
const figure = computed(() => {
  if (props.score >= 60) return 'text-highlighted'
  return props.score >= 50 ? 'text-default' : 'text-muted'
})
</script>

<template>
  <span class="relative inline-flex shrink-0 items-center justify-center" aria-hidden="true">
    <svg :viewBox="`0 0 ${BOX} ${BOX}`" class="absolute inset-0 size-full -rotate-90">
      <defs>
        <linearGradient :id="id" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0%" :stop-color="stops[0]" />
          <stop offset="100%" :stop-color="stops[1]" />
        </linearGradient>
      </defs>
      <circle :cx="BOX / 2" :cy="BOX / 2" :r="RADIUS" fill="none" stroke="white" stroke-opacity="0.09" :stroke-width="STROKE" />
      <circle
        v-if="share > 0"
        :cx="BOX / 2"
        :cy="BOX / 2"
        :r="RADIUS"
        fill="none"
        :stroke="`url(#${id})`"
        :stroke-width="STROKE"
        stroke-linecap="round"
        :stroke-dasharray="`${LENGTH * share} ${LENGTH}`"
      />
    </svg>
    <slot>
      <span class="text-xs font-bold leading-none tabular-nums" :class="figure">{{ score }}</span>
    </slot>
  </span>
</template>
