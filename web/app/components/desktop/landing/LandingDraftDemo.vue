<script setup lang="ts">
import type { ComponentPublicInstance } from 'vue'
import { getPositionIconUrl } from '#shared/utils/ddragon'
import { POSITIONS } from '#shared/utils/positions'
import { championIconUrl } from '~/utils/desktop-landing-sample'

/**
 * Champion select as the app 0.7 draws it, redrawn for `/download` (#2072, #2707): the strip with
 * both sides' bans and the clock (`DraftTopStrip`), both teams as tall cards with the lane duel
 * between them (`DraftScreen`, `DraftCard`, `DraftLaneDuel`), then the ranked picks from the
 * player's pool as a podium (`DraftSuggestions`). The picks arrive with their one-line reason, the
 * pointer clicks Ahri's card — the card itself hovers her — and the Lock in bar under it takes her
 * (#2465). The draft is a sample: the pick cards carry no figure (the app leads each with a
 * measured one; a sample has none to show) and the duel no lane win rate, for the same reason.
 *
 * Laid out at the app window's width at least, and scaled down to a narrower column, so it reads
 * as one screen on a phone too.
 */
defineProps<{ patch: string | null }>()

/** The width the scene is laid out at, in CSS pixels; it is scaled to its column below that. */
const DESIGN_WIDTH = 1040

type Slot = { key: string | null, tier?: string }
const ALLIES: Slot[] = [{ key: 'Aatrox', tier: 'A' }, { key: 'Vi', tier: 'S' }, { key: null }, { key: null }, { key: null }]
const ENEMIES: Slot[] = [{ key: 'Malphite', tier: 'B' }, { key: 'Viego', tier: 'A' }, { key: 'Orianna', tier: 'S' }, { key: null }, { key: null }]
const OUR_LANE = 2
const ALLY_BANS = ['Zed', 'Yasuo', 'Leblanc', null, null]
const ENEMY_BANS = ['Kayn', 'LeeSin', 'Akali', null, null]

const PICKS = [
  { key: 'Ahri', reason: 'vs Orianna' },
  { key: 'Syndra', reason: 'Safe blind' },
  { key: 'Viktor', reason: 'With Vi' },
  { key: 'Galio', reason: 'Strong mid', adds: 'Magic damage' },
  { key: 'Taliyah', reason: 'With Vi' },
  { key: 'Sylas', reason: 'vs Orianna' },
  { key: 'Hwei', reason: 'Safe blind' },
  { key: 'Lux', reason: 'Strong mid' },
] as const

// Beats: picks arrive one by one, the pointer reaches Ahri's card and clicks it (hovered), moves to
// the Lock in bar and clicks it (locked), then a hold.
const root = ref<HTMLElement | null>(null)
const ahriCard = ref<HTMLElement | null>(null)
const lockBar = ref<HTMLElement | null>(null)
// Both sit in the picks' v-for, where a plain string ref would collect an array.
const asElement = (el: Element | ComponentPublicInstance | null) => (el instanceof HTMLElement ? el : null)
const setAhriCard = (el: Element | ComponentPublicInstance | null) => (ahriCard.value = asElement(el))
const setLockBar = (el: Element | ComponentPublicInstance | null) => (lockBar.value = asElement(el))
const ARRIVED = PICKS.length // the beat at which the last pick is in
const BEATS = [500, ...PICKS.map(() => 200), 900, 450, 900, 450, 3400]
const { beat, reached, playing } = useSceneBeats(root, BEATS)
const picksIn = (index: number) => reached(1 + index)
const hovered = computed(() => reached(ARRIVED + 2))
const locked = computed(() => reached(ARRIVED + 4))
const secondsLeft = computed(() => (playing.value ? 27 - beat.value : 14))

// The scene's scale: its column's width over the design width, never above 1.
const frame = ref<HTMLElement | null>(null)
const scale = ref(1)
const height = ref<number | null>(null)
onMounted(() => {
  const outer = frame.value
  const inner = root.value
  if (!outer || !inner || typeof ResizeObserver === 'undefined') return
  const observer = new ResizeObserver(() => {
    scale.value = Math.min(1, outer.clientWidth / DESIGN_WIDTH)
    height.value = inner.offsetHeight * scale.value
  })
  observer.observe(outer)
  observer.observe(inner)
  onBeforeUnmount(() => observer.disconnect())
})

/** Where the pointer rests: on the control it is about to click, in the scene's own (unscaled) box. */
const pointer = ref({ x: 0, y: 0, visible: false, pressed: false })
function centreOf(control: HTMLElement | null) {
  const scene = root.value
  if (!control || !scene) return { x: 0, y: 0 }
  const box = control.getBoundingClientRect()
  const origin = scene.getBoundingClientRect()
  return { x: (box.left - origin.left + box.width / 2) / scale.value, y: (box.top - origin.top + box.height / 2) / scale.value }
}
watch(beat, (current) => {
  if (!playing.value) return
  const step = current - ARRIVED // 1: to the card, 2: its click, 3: to the lock, 4: its click
  const target = step >= 3 ? lockBar.value : step >= 1 ? ahriCard.value : null
  pointer.value = { ...centreOf(target), visible: step >= 1 && step <= 4, pressed: step === 2 || step === 4 }
})

const canonicalIcon = useCanonicalIcon()
const loadingArt = useCanonicalLoadingArt()
const loading = (key: string) => loadingArt(`https://ddragon.leagueoflegends.com/cdn/img/champion/loading/${key}_0.jpg`)
const tierColor = (tier?: string) => (tier ? `var(--color-tier-${tier.toLowerCase()})` : 'transparent')

/** Our own slot: empty with its lane glyph, Ahri greyed while hovered, then hers once locked. */
const ourSlot = computed<Slot & { tentative: boolean }>(() => {
  if (locked.value) return { key: 'Ahri', tier: 'A', tentative: false }
  if (hovered.value) return { key: 'Ahri', tentative: true }
  return { key: null, tentative: false }
})
const team = (side: 'ally' | 'enemy') => (side === 'ally'
  ? ALLIES.map((slot, index) => (index === OUR_LANE ? ourSlot.value : { ...slot, tentative: false }))
  : ENEMIES.map(slot => ({ ...slot, tentative: false })))
</script>

<template>
  <div ref="frame" class="overflow-hidden rounded-xl bg-default ring-1 ring-white/10" :style="height ? { height: `${height}px` } : undefined">
    <div
      ref="root"
      class="relative origin-top-left px-4 pb-4 pt-3"
      :style="scale < 1 ? { width: `${DESIGN_WIDTH}px`, scale } : undefined"
    >
      <!-- DraftTopStrip: our bans, the turn and its clock, their bans. -->
      <div class="grid grid-cols-[1fr_minmax(0,24rem)_1fr] items-center gap-4">
        <div v-for="(bans, side) in [ALLY_BANS, ENEMY_BANS]" :key="side" class="flex items-center gap-1" :class="side === 1 && 'order-3 flex-row-reverse'">
          <template v-for="(ban, index) in bans" :key="index">
            <img v-if="ban && patch" :src="canonicalIcon(championIconUrl(ban, patch))" alt="" width="32" height="32" class="size-8 rounded-md object-cover opacity-60 grayscale">
            <span v-else class="flex size-8 items-center justify-center rounded-md bg-elevated ring-1 ring-inset ring-default">
              <UIcon name="i-lucide-ban" class="size-3.5 text-ink-700" />
            </span>
          </template>
        </div>
        <div class="order-2 flex min-w-0 flex-col gap-1.5">
          <div class="flex items-baseline justify-between">
            <span class="stat-label">{{ locked ? 'Locked in' : 'Your pick' }}</span>
            <span class="stat-value text-xl leading-none">{{ secondsLeft }}</span>
          </div>
          <div class="h-1 overflow-hidden rounded-full bg-accented">
            <div class="h-full rounded-full bg-ink-300 transition-[width] duration-700 ease-linear motion-reduce:transition-none" :style="{ width: `${(secondsLeft / 30) * 100}%` }" />
          </div>
        </div>
      </div>

      <!-- Both teams, the lane duel between them. -->
      <div class="mt-3 grid grid-cols-[minmax(0,1fr)_8.5rem_minmax(0,1fr)] gap-3">
        <div v-for="side in (['ally', 'enemy'] as const)" :key="side" :class="side === 'enemy' && 'order-3'">
          <div class="grid h-[140px] grid-cols-5 gap-1.5">
            <div
              v-for="(slot, index) in team(side)"
              :key="index"
              class="relative overflow-hidden rounded-lg bg-elevated transition-[box-shadow] duration-300"
              :class="index === OUR_LANE && (side === 'ally' ? hovered && 'ring-2 ring-primary shadow-[0_0_20px_-8px_var(--color-rosegold-400)]' : hovered && 'ring-2 ring-primary/35') || 'ring-1 ring-white/5'"
              :style="{ '--tier': tierColor(slot.tier) }"
            >
              <span class="absolute inset-x-0 top-0 z-10 h-0.5" :class="side === 'ally' ? 'bg-ally/70' : 'bg-enemy/70'" />
              <template v-if="slot.key">
                <div class="absolute inset-0 bg-cover bg-[50%_14%] transition" :class="slot.tentative && 'opacity-55 grayscale'" :style="{ backgroundImage: `url(${loading(slot.key)})` }" />
                <div class="landing-card-floor pointer-events-none absolute inset-0" />
                <TierBadge v-if="slot.tier && !slot.tentative" stacked :tier="slot.tier" class="absolute bottom-2 left-2" />
                <span v-if="slot.tentative" class="stat-label absolute inset-x-0 bottom-2 text-center text-muted!">Hovering</span>
              </template>
              <div v-else class="flex size-full items-center justify-center">
                <img :src="canonicalIcon(getPositionIconUrl(POSITIONS[index]!))" alt="" width="28" height="28" class="size-7 opacity-25">
              </div>
            </div>
          </div>
          <div class="mt-1.5 grid grid-cols-5 gap-1.5">
            <img v-for="lane in POSITIONS" :key="lane" :src="canonicalIcon(getPositionIconUrl(lane))" alt="" width="14" height="14" class="mx-auto size-3.5 opacity-50">
          </div>
        </div>

        <!-- DraftLaneDuel: the lane, our champion against theirs. -->
        <div class="order-2 flex flex-col items-center justify-center gap-2.5 pb-6 text-center">
          <img :src="canonicalIcon(getPositionIconUrl('MIDDLE'))" alt="" width="20" height="20" class="size-5 opacity-80">
          <div class="flex items-center gap-2">
            <div class="size-12 overflow-hidden rounded-lg bg-elevated ring-2 ring-primary">
              <img v-if="hovered && patch" :src="canonicalIcon(championIconUrl('Ahri', patch))" alt="" width="48" height="48" class="size-full object-cover">
            </div>
            <span class="text-[10px] font-semibold uppercase tracking-widest text-dimmed">vs</span>
            <div class="size-12 overflow-hidden rounded-lg bg-elevated ring-2 ring-primary/35">
              <img v-if="patch" :src="canonicalIcon(championIconUrl('Orianna', patch))" alt="" width="48" height="48" class="size-full object-cover">
            </div>
          </div>
          <span class="stat-label">Middle</span>
        </div>
      </div>

      <!-- DraftSuggestions: the header, then the podium of picks from the player's pool. -->
      <div class="mt-4 flex items-center gap-4">
        <p class="text-base font-semibold text-highlighted">Your pick</p>
        <div class="ml-auto flex items-center gap-3">
          <span class="flex items-center gap-2">
            <span class="flex h-4 w-7 items-center rounded-full bg-primary p-0.5"><span class="ml-auto size-3 rounded-full bg-white" /></span>
            <span class="stat-label">My pool</span>
          </span>
          <span class="flex h-8 w-48 items-center gap-2 rounded-md px-2.5 text-sm text-dimmed ring-1 ring-inset ring-accented">
            <UIcon name="i-lucide-search" class="size-4" />Search a champion
          </span>
        </div>
      </div>
      <ul class="mt-3 flex h-[232px] items-end gap-2.5">
        <li
          v-for="(pick, index) in PICKS"
          :key="pick.key"
          class="landing-rise flex h-full w-[112px] shrink-0 flex-col justify-end gap-1.5"
          :class="{ 'is-on': picksIn(index) }"
        >
          <div
            :ref="index === 0 ? setAhriCard : undefined"
            class="relative w-full overflow-hidden rounded-lg bg-elevated transition-shadow duration-300"
            :class="index === 0 && hovered ? 'ring-2 ring-primary shadow-[0_0_24px_-8px_var(--color-rosegold-400)]' : 'ring-1 ring-white/5'"
            :style="{ height: `${Math.round(Math.max(0.78, 1 - index * 0.035) * (index === 0 && hovered ? 84 : 100))}%` }"
          >
            <div class="absolute inset-0 bg-cover bg-[50%_12%]" :style="{ backgroundImage: `url(${loading(pick.key)})` }" />
            <div class="absolute inset-0 bg-gradient-to-t from-ink-950 via-ink-950/40 via-30% to-transparent to-60%" />
            <span v-if="index === 0" class="absolute right-1.5 top-1.5 flex size-6 items-center justify-center rounded-md bg-ink-950/70 text-default backdrop-blur-sm">
              <UIcon name="i-lucide-book-open" class="size-3.5" />
            </span>
            <div class="absolute inset-x-0 bottom-0 flex flex-col gap-1 p-2">
              <p class="truncate text-[13px] font-semibold text-highlighted">{{ pick.key }}</p>
              <p class="truncate text-[11px] leading-tight text-muted">{{ pick.reason }}</p>
              <span v-if="'adds' in pick" class="flex w-fit items-center gap-1 whitespace-nowrap rounded bg-ink-950/70 px-1.5 py-0.5 text-[10px] font-medium leading-none text-stat-mr ring-1 ring-white/10">
                <UIcon name="i-lucide-plus" class="size-2.5" />{{ pick.adds }}
              </span>
            </div>
          </div>
          <!-- Our hover's card carries the lock (#2465). -->
          <span
            v-if="index === 0 && hovered"
            :ref="setLockBar"
            class="keycap flex h-8 items-center justify-center gap-1.5 rounded-md text-xs font-semibold transition-colors duration-300"
            :class="locked ? 'bg-elevated text-dimmed' : 'bg-primary text-inverted'"
          ><UIcon name="i-lucide-lock" class="size-4" />{{ locked ? 'Locked in' : 'Lock in' }}</span>
        </li>
      </ul>

      <!-- The pointer, only while the scene plays. -->
      <UIcon
        v-if="playing"
        name="i-lucide-mouse-pointer-2"
        class="landing-pointer absolute left-0 top-0 size-5 text-white drop-shadow-[0_1px_2px_rgb(0_0_0/0.8)]"
        :class="[!pointer.visible && 'opacity-0', pointer.pressed && 'scale-85']"
        :style="{ translate: `${pointer.x - 4}px ${pointer.y - 3}px` }"
      />
    </div>
  </div>
</template>

<style scoped>
/* The app's `card-floor` (desktop/app/app/assets/css/main.css): the card's floor washed in its tier's colour. */
.landing-card-floor {
  background:
    linear-gradient(to top, color-mix(in oklch, var(--tier, transparent) 42%, transparent) 0%, transparent 55%),
    linear-gradient(to top, color-mix(in oklch, var(--color-ink-950) 85%, transparent) 0%, transparent 45%);
}

.landing-rise {
  opacity: 0;
  translate: 0 10px;
  transition: opacity 400ms cubic-bezier(0.2, 0, 0, 1), translate 400ms cubic-bezier(0.2, 0, 0, 1);
}

.landing-rise.is-on {
  opacity: 1;
  translate: 0 0;
}

.landing-pointer {
  transition: translate 750ms cubic-bezier(0.4, 0, 0.2, 1), opacity 300ms ease, scale 120ms ease;
}

@media (prefers-reduced-motion: reduce) {
  .landing-rise { transition: none; }
}
</style>
