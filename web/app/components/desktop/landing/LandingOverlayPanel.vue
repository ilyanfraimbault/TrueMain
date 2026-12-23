<script setup lang="ts">
import type { StaticItemData } from '#shared/types/static-data'
import { formatDuration } from '#common/utils/durations'
import {
  MINIMAP_ICONS,
  SAMPLE_BUILD_ORDER,
  SAMPLE_BUILD_PATH,
  SAMPLE_CLOCK,
  SAMPLE_NEXT_ITEM,
  SAMPLE_OBJECTIVES,
  SAMPLE_PACE,
  SAMPLE_PACE_REFERENCE,
  sampleWinProbability,
} from '~/utils/desktop-landing-sample'

/**
 * One of the in-game overlay's panels on `/download`: the app's own panel
 * component (`web/layers/common/app/components/overlay`, `game/GameBuild*`) in the
 * overlay window's plain frame, at its width in game, fed with the page's sample.
 * An illustration, so the page hides it from assistive tech; the section's copy
 * says what each panel does.
 */
export type LandingOverlayPanelKind = 'next-item' | 'win-probability' | 'pace' | 'objectives'

const props = defineProps<{
  panel: LandingOverlayPanelKind
  patch: string | null
  items: Record<number, StaticItemData> | null
}>()

/** The app's panel widths, in points (`PANEL_WIDTHS`). */
const WIDTHS: Record<LandingOverlayPanelKind, number> = { 'next-item': 232, 'win-probability': 160, 'pace': 176, 'objectives': 292 }

const ours = Math.round(sampleWinProbability() * 100)

/** The item map's entries, read only once a patch is known: before it, the icons are empty slots. */
const statics = computed(() => (props.patch ? props.items ?? {} : {}))
const nextItem = computed(() => statics.value[SAMPLE_NEXT_ITEM.itemId] ?? null)

/** The pills as the app reads them off the shell's timers at the sample's clock: the grubs gone, Baron waiting on the Herald. */
const canonicalIcon = useCanonicalIcon()
const minimap = (name: string) => canonicalIcon(`${MINIMAP_ICONS}/${name}.png`)!
const { drakes, next, spawns } = SAMPLE_OBJECTIVES
const PILLS = ([
  { key: 'dragon', name: 'Infernal', icon: minimap(`dragon_${next}`), at: spawns.dragon, waiting: false },
  { key: 'herald', name: 'Rift Herald', icon: minimap('riftherald'), at: spawns.herald, waiting: false },
  { key: 'baron', name: 'Baron Nashor', icon: minimap('baron'), at: spawns.baron, waiting: true },
] as const).map(pill => ({
  key: pill.key,
  name: pill.name,
  icon: pill.icon,
  state: pill.waiting ? 'waiting' as const : 'countdown' as const,
  countdown: formatDuration(pill.at - SAMPLE_CLOCK),
  soon: !pill.waiting && pill.at - SAMPLE_CLOCK <= 60,
}))
const race = (elements: readonly string[]) => elements.map(element => ({ element, icon: minimap(`dragon_${element}`) }))
</script>

<template>
  <div class="bg-default px-3 py-2.5 text-default" :style="{ width: `${WIDTHS[panel]}px` }">
    <div v-if="panel === 'next-item'" class="space-y-1.5">
      <OverlayNextItemCard :item="nextItem" :name="nextItem?.name ?? 'Infinity Edge'" :missing="SAMPLE_NEXT_ITEM.missing" />
      <GameBuildPath :path="SAMPLE_BUILD_PATH" :statics="statics" :size="20" />
      <GameBuildOrder :steps="SAMPLE_BUILD_ORDER" :statics="statics" :size="18" />
    </div>
    <OverlayWinProbabilityBar v-else-if="panel === 'win-probability'" :ours="ours" />
    <OverlayStats v-else-if="panel === 'pace'" :samples="SAMPLE_PACE" :reference="SAMPLE_PACE_REFERENCE" />
    <OverlayObjectivesStrip
      v-else
      :pills="PILLS"
      :blue="race(drakes.ally)"
      :red="race(drakes.enemy)"
      :next="{ icon: minimap(`dragon_${next}`), label: 'Infernal' }"
    />
  </div>
</template>
