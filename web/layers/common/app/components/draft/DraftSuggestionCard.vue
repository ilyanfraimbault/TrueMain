<script setup lang="ts">
/**
 * One suggested pick or ban, poster-sized and sober: the champion's loading
 * art, its tier, and its leading reason — the figure over the card, the reason
 * in a few words under the name. Every card that carries a figure carries the
 * same kind (the draft endpoint's measured delta or rate, never the ranking
 * score); one with no measured reason carries none rather than another kind of
 * number, and a reason without a figure (`/download`'s sample) only its line.
 * No tooltip: what the card says is on it.
 *
 * The default slot covers the card (its click: a selection on our pick or ban,
 * else the build); the `corner` slot sits over the art's top-right corner,
 * above that cover. A `status` says, over the art, why it cannot be selected
 * or the question an armed click asks. Focus only rings the card: nothing on it grows or appears, so the
 * podium holds still under the cursor. Selected, it is that ring and a lift, no glow, like the selected
 * `DraftCard` (#2813).
 * A pick that answers a one-sided team's damage mix carries a note, and
 * the player's own recent games on it a chip — both said, never scored.
 */
const props = defineProps<{
  champion: { name: string, art: string | null }
  /** The strongest reason behind the suggestion, in words: its figure (when measured), its short line, its tone. */
  lead: { headline: string | null, unit: string, short: string, tone: 'good' | 'bad' | 'neutral' } | null
  /** Few games behind every reason: drawn as unproven. */
  thin: boolean
  tier: string | null
  focused: boolean
  /** Height of the card in the podium, 0..1 of the row. */
  height: number
  /** The damage the pick adds to our team's mix, when it answers it. */
  note?: { adds: 'physical' | 'magic' } | null
  /** The player's own recent games on the champion, from their client, in a few words — said, never scored. */
  comfort?: string | null
  /** What the card says about selecting it: why it cannot be, or the question an armed click asks. */
  status?: { text: string, tone: 'primary' | 'warning' | 'muted' } | null
}>()

/** White for a figure that helps, muted for one that hurts: the rose stays the selection's alone. */
const tone = computed(() => {
  if (!props.lead || props.thin) return 'text-dimmed'
  return props.lead.tone === 'bad' ? 'text-muted' : 'text-highlighted'
})
</script>

<template>
  <!-- The selected card lifts as a whole; the art box itself takes no transform or filter, which would make it a
       stacking context and bury its corner under the card's cover. -->
  <div class="group relative flex h-full w-[112px] shrink-0 flex-col justify-end gap-1.5 transition-transform duration-200" :class="focused && '-translate-y-1'">
    <!-- The line keeps its height when the card has no figure, so the podium's tops stay a staircase. -->
    <p class="h-[22px] text-center text-[22px] font-bold tabular-nums leading-none tracking-tight" :class="tone">
      <template v-if="lead?.headline">{{ lead.headline }}<span class="text-[11px] font-medium text-dimmed"> {{ lead.unit }}</span></template>
    </p>

    <div
      class="relative w-full overflow-hidden rounded-lg bg-elevated transition-shadow duration-200"
      :class="focused ? 'ring-2 ring-primary' : 'ring-1 ring-white/5'"
      :style="{ height: `${Math.round(height * 100)}%` }"
    >
      <div
        class="pointer-events-none absolute inset-0 overflow-hidden transition-[filter] duration-200 group-hover:brightness-110 group-hover:saturate-125"
        :class="thin && 'opacity-70'"
        aria-hidden="true"
      >
        <img v-if="champion.art" :key="champion.art" :src="champion.art" alt="" class="img-skeleton size-full object-cover object-[50%_12%]" decoding="async">
      </div>
      <div class="absolute inset-0 bg-gradient-to-t from-ink-950 via-ink-950/40 via-30% to-transparent to-60%" />

      <div class="absolute inset-x-0 bottom-0 flex flex-col gap-1 p-2">
        <p class="truncate text-[13px] font-semibold text-highlighted">{{ champion.name }}</p>
        <p v-if="lead" class="truncate text-[11px] leading-tight text-muted">{{ lead.short }}</p>
        <UBadge v-if="lead && thin" color="neutral" variant="soft" size="sm" class="self-start">Few games</UBadge>
        <span
          v-if="note"
          class="flex w-fit items-center gap-1 self-start whitespace-nowrap rounded bg-ink-950/70 px-1.5 py-0.5 text-[10px] font-medium leading-none ring-1 ring-white/10"
          :class="note.adds === 'magic' ? 'text-stat-mr' : 'text-stat-ad'"
        >
          <UIcon name="i-lucide-plus" class="size-2.5" />{{ note.adds === 'magic' ? 'Magic damage' : 'Physical damage' }}
        </span>
        <span
          v-if="comfort"
          class="flex w-fit items-center gap-1 self-start whitespace-nowrap rounded bg-ink-950/70 px-1.5 py-0.5 text-[10px] font-medium leading-none text-muted ring-1 ring-white/10"
        >
          <UIcon name="i-lucide-user" class="size-2.5" />{{ comfort }}
        </span>
      </div>
      <TierBadge v-if="tier" stacked :tier="tier" class="absolute left-2 top-2 scale-75 origin-top-left" />
      <span
        v-if="status"
        class="absolute inset-x-1.5 top-1/2 -translate-y-1/2 rounded bg-ink-950/80 px-1.5 py-1 text-center text-[11px] font-semibold leading-tight ring-1 backdrop-blur-sm"
        :class="{ primary: 'text-primary ring-primary/40', warning: 'text-warning ring-warning/40', muted: 'text-muted ring-white/10' }[status.tone]"
      >{{ status.text }}</span>
      <!-- Inside the art yet above the card's cover: the art box makes no stacking context. -->
      <div v-if="$slots.corner" class="absolute right-1.5 top-1.5 z-10 opacity-0 transition-opacity group-hover:opacity-100 group-focus-within:opacity-100">
        <slot name="corner" />
      </div>
    </div>
    <slot />
  </div>
</template>
