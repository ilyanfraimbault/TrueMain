<script setup lang="ts">
import type { StaticSummonerSpellData } from '#shared/types/static-data'
import type { BoardSeat } from '~/utils/game-board'

/**
 * A player's champion on the board. Once the game runs it also carries their
 * level and summoner spells, and goes grey while they are dead, under the
 * seconds left before they are back — counted down from the respawn time the
 * game gave at the death.
 */
const props = withDefaults(defineProps<{
  seat: BoardSeat
  /** Seconds of game time now; null while the game loads. */
  clock?: number | null
  mirrored?: boolean
}>(), { clock: null, mirrored: false })

const { nameOf, portraitOf, portraitOfAlias } = useChampionStatics()
const { summoners, pending } = useStaticData()

const live = computed(() => props.seat.live)
const portrait = computed(() => (live.value
  ? portraitOfAlias(live.value.champion)
  : props.seat.championId === null ? null : portraitOf(props.seat.championId)))
const name = computed(() => live.value?.championName ?? (props.seat.championId === null ? '' : nameOf(props.seat.championId)))

/** Summoner spells by Data Dragon id, read off the icon file the static map keeps (`SummonerFlash.png`). */
const spellsByKey = computed(() => {
  const out = new Map<string, StaticSummonerSpellData>()
  for (const spell of Object.values(summoners.value)) {
    const file = spell.iconUrl.split('/').pop()?.replace(/\.png$/, '')
    if (file) out.set(file, spell)
  }
  return out
})

const respawnIn = computed(() => {
  const at = live.value?.respawnAt
  if (!live.value?.dead || at === null || at === undefined || props.clock === null) return null
  return Math.max(0, Math.ceil(at - props.clock))
})
</script>

<template>
  <div class="flex shrink-0 items-center gap-1" :class="mirrored && 'flex-row-reverse'">
    <div class="relative">
      <div class="relative size-9 overflow-hidden rounded-lg bg-elevated ring-1 ring-white/10">
        <img v-if="portrait" :src="portrait" :alt="name" class="img-skeleton size-full object-cover" :class="live?.dead && 'opacity-40 grayscale'">
        <span v-if="respawnIn" class="absolute inset-0 flex items-center justify-center stat-value text-sm text-highlighted drop-shadow-[0_1px_2px_rgb(0_0_0/0.9)]">{{ respawnIn }}</span>
      </div>
      <span
        v-if="live"
        class="absolute -bottom-1 rounded-sm bg-default px-1 text-[10px] font-bold leading-3.5 tabular-nums text-muted ring-1 ring-default"
        :class="mirrored ? '-left-1' : '-right-1'"
      >{{ live.level }}</span>
    </div>

    <div v-if="live?.spells.length" class="flex flex-col gap-0.5">
      <GameTooltipSummonerSpellIcon
        v-for="(spell, index) in live.spells"
        :key="index"
        :spell="spellsByKey.get(spell.key) ?? null"
        :fallback-label="spell.name"
        :pending="pending"
        :settled="!pending"
        :width="17"
        :height="17"
        class="size-[17px] rounded-sm"
      />
    </div>
  </div>
</template>
