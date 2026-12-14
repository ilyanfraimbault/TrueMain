<script setup lang="ts">
import { useMediaQuery, useMounted } from '@vueuse/core'
import type { StaticItemData } from '#shared/types/static-data'
import type { LandingOverlayPanelKind } from './LandingOverlayPanel.vue'

/**
 * The in-game moment: the overlay's panels arrive on the screen one by one as
 * the visitor scrolls through the steps. On a wide screen the screen stays
 * pinned beside the steps and the step crossing the middle of the viewport is
 * the one drawn; on a narrow one the screen shows every panel at once above the
 * list. Reduced motion keeps the steps — the visitor's own scroll drives them —
 * and only drops the transitions. One short line per step.
 */
defineProps<{ patch: string | null, items: Record<number, StaticItemData> | null }>()

const STEPS: { panel: LandingOverlayPanelKind, title: string, body: string }[] = [
  { panel: 'win-probability', title: 'Who is ahead', body: 'Both sides\' chance to win, live.' },
  { panel: 'pace', title: 'Your pace', body: 'CS and gold per minute against your rank.' },
  { panel: 'next-item', title: 'What to buy next', body: 'The true mains\' next item, part by part.' },
  { panel: 'objectives', title: 'Objective timers', body: 'Dragon, Herald and Baron, counted down.' },
]

// Read once mounted: the server cannot know the width, and the first client render must match its HTML.
const mounted = useMounted()
const wideQuery = useMediaQuery('(min-width: 1024px)')
const wide = computed(() => mounted.value && wideQuery.value)
const active = ref(STEPS.length - 1)
const steps = ref<HTMLElement[]>([])

onMounted(() => {
  // The step drawn is the last one whose text has risen past the middle of the viewport, beside the
  // pinned screen — its centre, not its top: a step is a tall block with its text in the middle, so
  // its top crosses long before the visitor reaches the words. Read on scroll rather than from
  // intersections, which a fast scroll (or a jump to an anchor) can skip entirely.
  let frame = 0
  const read = () => {
    frame = 0
    const line = window.innerHeight * 0.55
    const passed = steps.value.filter((step) => {
      const box = step.getBoundingClientRect()
      return box.top + box.height / 2 < line
    }).length
    active.value = Math.max(0, passed - 1)
  }
  const onScroll = () => (frame ||= requestAnimationFrame(read))
  window.addEventListener('scroll', onScroll, { passive: true })
  read()
  onBeforeUnmount(() => {
    window.removeEventListener('scroll', onScroll)
    cancelAnimationFrame(frame)
  })
})

const scrolly = computed(() => wide.value)
const current = computed(() => (scrolly.value ? active.value : STEPS.length - 1))
const shown = computed(() => STEPS.slice(0, current.value + 1).map(step => step.panel))
// A step the scroll has not reached, or has left, steps its text down a grey
// rather than fading: faded, the copy fell to 1.7–3.1:1 on the page (#2758);
// `muted` and `dimmed` both clear AA. Only on `lg`, where the steps scroll.
const isDimmed = (index: number) => scrolly.value && index !== current.value
</script>

<template>
  <div class="grid gap-10 lg:grid-cols-[minmax(0,20rem)_minmax(0,1fr)] lg:gap-14">
    <ol class="order-2 flex flex-col gap-8 lg:order-1 lg:gap-0">
      <li
        v-for="(step, index) in STEPS"
        :key="step.panel"
        ref="steps"
        class="lg:flex lg:min-h-[50vh] lg:flex-col lg:justify-center"
      >
        <p class="flex items-center gap-2 text-sm tabular-nums text-dimmed">
          <span class="font-medium" :class="!scrolly || index === current ? 'text-primary' : 'text-dimmed'">{{ index + 1 }}</span>
          <span class="h-px w-6 bg-white/15" />
        </p>
        <h3 class="mt-3 text-lg font-semibold transition-colors duration-300 motion-reduce:transition-none" :class="isDimmed(index) ? 'text-muted' : 'text-highlighted'">
          {{ step.title }}
        </h3>
        <p class="mt-2 text-sm leading-relaxed text-pretty transition-colors duration-300 motion-reduce:transition-none" :class="isDimmed(index) ? 'text-dimmed' : 'text-muted'">
          {{ step.body }}
        </p>
      </li>
    </ol>

    <div class="order-1 lg:order-2">
      <div class="lg:sticky lg:top-[max(6rem,calc(50vh-16rem))]">
        <DesktopLandingGameScreen :shown="shown" :patch="patch" :items="items" aria-hidden="true" />
      </div>
    </div>
  </div>
</template>
