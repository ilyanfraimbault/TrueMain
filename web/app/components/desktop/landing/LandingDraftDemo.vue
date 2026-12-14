<script setup lang="ts">
import type { ComponentPublicInstance } from 'vue'
import { useElementSize } from '@vueuse/core'
import { getPositionIconUrl } from '#shared/utils/ddragon'
import { POSITIONS } from '#shared/utils/positions'
import { championIconUrl } from '~/utils/desktop-landing-sample'

/**
 * Champion select on `/download`, drawn with the app's own components over a
 * sample draft (`web/layers/common/app/components/draft`): the strip with both
 * sides' bans and the clock (`DraftTopStrip`), both teams as tall cards
 * (`DraftCard`) with the lane duel between them (`DraftLaneDuel`), then the
 * ranked picks from the player's pool as a podium (`DraftSuggestionCard`) over
 * the one Lock in button. The picks arrive with their one-line reason, the
 * pointer clicks Ahri's card — the card itself hovers her — and the button
 * takes her. The draft is a sample: the pick cards carry no figure (the app
 * leads each with a measured one; a sample has none to show) and the duel no
 * lane win rate, for the same reason.
 *
 * Laid out at the app window's width at least, and scaled down to a narrower
 * column, so it reads as one screen on a phone too. Inert: it shows the app, it
 * is not one.
 */
const props = defineProps<{ patch: string | null }>()

/** The width the scene is laid out at, in CSS pixels; it is scaled to its column below that. */
const DESIGN_WIDTH = 1040

type Slot = { key: string | null, tier?: string }
const ALLIES: Slot[] = [{ key: 'Aatrox', tier: 'A' }, { key: 'Vi', tier: 'S' }, { key: null }, { key: null }, { key: null }]
const ENEMIES: Slot[] = [{ key: 'Malphite', tier: 'B' }, { key: 'Viego', tier: 'A' }, { key: 'Orianna', tier: 'S' }, { key: null }, { key: null }]
const OUR_LANE = 2
const ALLY_BANS = ['Zed', 'Yasuo', 'Leblanc']
const ENEMY_BANS = ['Kayn', 'LeeSin', 'Akali']

const PICKS = [
  { key: 'Ahri', reason: 'vs Orianna' },
  { key: 'Syndra', reason: 'Safe blind' },
  { key: 'Viktor', reason: 'With Vi' },
  { key: 'Galio', reason: 'Strong mid', adds: 'magic' as const },
  { key: 'Taliyah', reason: 'With Vi' },
  { key: 'Sylas', reason: 'vs Orianna' },
  { key: 'Hwei', reason: 'Safe blind' },
  { key: 'Lux', reason: 'Strong mid' },
]

// Beats: picks arrive one by one, the pointer reaches Ahri's card and clicks it (hovered), moves to
// the Lock in button and clicks it (locked), then a hold.
const root = ref<HTMLElement | null>(null)
const ahriCard = ref<HTMLElement | null>(null)
const lockButton = ref<HTMLElement | null>(null)
// Ahri's card sits in the picks' v-for, where a plain string ref would collect an array.
const setAhriCard = (el: Element | ComponentPublicInstance | null) => (ahriCard.value = el instanceof HTMLElement ? el : null)
const ARRIVED = PICKS.length // the beat at which the last pick is in
const BEATS = [500, ...PICKS.map(() => 200), 900, 450, 900, 450, 3400]
const { beat, reached, playing } = useSceneBeats(root, BEATS)
const picksIn = (index: number) => reached(1 + index)
const hovered = computed(() => reached(ARRIVED + 2))
const locked = computed(() => reached(ARRIVED + 4))
const secondsLeft = computed(() => (playing.value ? 27 - beat.value : 14))

// The scene's scale: its column's width over the design width, never above 1.
const frame = ref<HTMLElement | null>(null)
const { width: frameWidth } = useElementSize(frame)
const { height: sceneHeight } = useElementSize(root, undefined, { box: 'border-box' })
const scale = computed(() => (frameWidth.value ? Math.min(1, frameWidth.value / DESIGN_WIDTH) : 1))
const height = computed(() => (sceneHeight.value ? sceneHeight.value * scale.value : null))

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
  let target: HTMLElement | null = null
  if (step >= 3) target = lockButton.value
  else if (step >= 1) target = ahriCard.value
  pointer.value = { ...centreOf(target), visible: step >= 1 && step <= 4, pressed: step === 2 || step === 4 }
})

const canonicalIcon = useCanonicalIcon()
const loadingArt = useCanonicalLoadingArt()
const nameOf = (key: string) => key.replace(/([a-z])([A-Z])/g, '$1 $2')
const portrait = (key: string) => (props.patch ? canonicalIcon(championIconUrl(key, props.patch)) ?? null : null)
const art = (key: string) => loadingArt(`https://ddragon.leagueoflegends.com/cdn/img/champion/loading/${key}_0.jpg`) ?? null
const face = (key: string | null) => (key ? { name: nameOf(key), portrait: portrait(key) } : null)
const tierColor = (tier?: string) => (tier ? `var(--color-tier-${tier.toLowerCase()})` : 'transparent')

/** Our own slot: empty, Ahri greyed while hovered, then hers once locked. */
const ourSlot = computed<Slot & { locked: boolean }>(() => {
  if (locked.value) return { key: 'Ahri', tier: 'A', locked: true }
  if (hovered.value) return { key: 'Ahri', locked: false }
  return { key: null, locked: false }
})
const team = (side: 'ally' | 'enemy') => (side === 'ally'
  ? ALLIES.map((slot, index) => (index === OUR_LANE ? ourSlot.value : { ...slot, locked: true }))
  : ENEMIES.map(slot => ({ ...slot, locked: true })))
/** As in the app: our slot is the one ringed, even empty, the picks being for it; its lane opponent faintly. */
function ringOf(side: 'ally' | 'enemy', index: number) {
  if (index !== OUR_LANE) return null
  return side === 'ally' ? 'selected' : 'opponent'
}

/** The podium: the best card full height, each next one a step lower, down to a floor (`DraftSuggestions`). */
const heightOf = (index: number) => Math.max(0.78, 1 - index * 0.035)
</script>

<template>
  <div ref="frame" class="overflow-hidden rounded-xl bg-default ring-1 ring-white/10" :style="height ? { height: `${height}px` } : undefined" inert>
    <div
      ref="root"
      class="relative flex origin-top-left flex-col gap-3 px-4 pb-4 pt-3"
      :style="scale < 1 ? { width: `${DESIGN_WIDTH}px`, scale } : undefined"
    >
      <DraftTopStrip
        :ally-bans="ALLY_BANS.map(face)"
        :enemy-bans="ENEMY_BANS.map(face)"
        :seconds-left="secondsLeft"
        :phase-seconds="30"
        :label="locked ? 'Locked in' : 'Your pick'"
      />

      <!-- Both teams, the lane duel between them, as `DraftScreen` lays them out. -->
      <div class="grid grid-cols-[minmax(0,1fr)_8.5rem_minmax(0,1fr)] gap-3">
        <div v-for="side in (['ally', 'enemy'] as const)" :key="side" class="grid grid-cols-5 gap-1.5" :class="side === 'enemy' && 'order-3'">
          <div v-for="(slot, index) in team(side)" :key="index" class="flex min-w-0 flex-col items-center gap-1.5">
            <DraftCard
              class="h-[140px]"
              :style="{ '--tier': tierColor(slot.tier) }"
              :champion="slot.key ? { name: nameOf(slot.key), art: art(slot.key) } : null"
              :lane="POSITIONS[index]"
              :ring="ringOf(side, index)"
              :team="side"
              :tentative="slot.key !== null && !slot.locked"
            >
              <template v-if="slot.key">
                <div class="card-floor pointer-events-none absolute inset-0" />
                <TierBadge v-if="slot.tier && slot.locked" stacked :tier="slot.tier" class="absolute bottom-2 left-2" />
              </template>
            </DraftCard>
            <div class="flex h-5 items-center justify-center">
              <img v-if="slot.key" :src="canonicalIcon(getPositionIconUrl(POSITIONS[index]!))" alt="" class="size-4">
            </div>
          </div>
        </div>

        <DraftLaneDuel
          class="order-2 pb-6"
          :champion="face(hovered ? 'Ahri' : null)"
          :opponent="face('Orianna')"
          position="MIDDLE"
          :win-rate="null"
          :pending="false"
        />
      </div>

      <!-- `DraftSuggestions`: its header, the podium of picks from the player's pool, the one commit button. -->
      <div class="flex flex-col gap-3">
        <div class="flex items-center gap-4">
          <p class="text-base font-semibold text-highlighted">Your pick</p>
          <div class="ml-auto flex items-center gap-3">
            <USwitch :model-value="true" label="My pool" size="sm" :ui="{ label: 'stat-label' }" />
            <UInput icon="i-lucide-search" placeholder="Search a champion" size="sm" class="w-48" />
          </div>
        </div>
        <div class="flex h-[232px] items-end gap-2.5 px-1 pb-1 pt-2">
          <div
            v-for="(pick, index) in PICKS"
            :key="pick.key"
            :ref="index === 0 ? setAhriCard : undefined"
            class="landing-rise h-full shrink-0"
            :class="{ 'is-on': picksIn(index) }"
          >
            <DraftSuggestionCard
              :champion="{ name: pick.key, art: art(pick.key) }"
              :lead="{ headline: null, unit: '', short: pick.reason, tone: 'neutral' }"
              :thin="false"
              :tier="null"
              :focused="index === 0 && hovered"
              :height="heightOf(index)"
              :note="pick.adds ? { adds: pick.adds } : null"
            />
          </div>
        </div>
        <div class="flex justify-center">
          <span ref="lockButton" class="inline-flex">
            <UButton
              color="neutral"
              variant="subtle"
              icon="i-lucide-lock"
              label="Lock in"
              class="justify-center px-5 font-semibold"
              :disabled="!hovered || locked"
            />
          </span>
        </div>
      </div>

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
