<script setup lang="ts">
import { formatKilo } from '#common/utils/match-detail-format'
import { resultTone } from '#common/utils/result-tone'

// A scoreboard player's damage to champions: the bar first, then the figure and
// its per-minute rate under it. The bar is in its side's result colour; the
// side's top dealer gets it at full strength so the carry reads at a glance.
const props = defineProps<{
  damage: number
  damagePerMin: number
  /** Highest damage on the side — the bar's full width. */
  maxDamage: number
  /** Whether the side won, for the bar's colour. */
  win: boolean
}>()

const isTop = computed(() => props.damage === props.maxDamage)
const percent = computed(() => props.maxDamage > 0 ? Math.round((props.damage / props.maxDamage) * 100) : 0)
</script>

<template>
  <div class="flex w-[6.5rem] flex-col gap-1">
    <div class="h-1.5 w-full overflow-hidden rounded-full bg-white/8">
      <div
        class="h-full rounded-full transition-[width]"
        :class="[resultTone(win).bar, !isTop && 'opacity-60']"
        :style="{ width: `${percent}%` }"
      />
    </div>
    <span class="whitespace-nowrap text-2xs leading-none tabular-nums">
      <span class="font-semibold text-default">{{ formatKilo(damage) }}</span>
      <span class="text-muted"> ({{ Math.round(damagePerMin) }}/m)</span>
    </span>
  </div>
</template>
