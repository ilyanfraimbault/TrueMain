<script setup lang="ts">
/**
 * The overlay's win probability as it reads: our side's chance on the left in
 * blue, theirs on the right in red (blue and red sides when spectating) — the
 * colours say which is which, so no labels. The app runs the model over the
 * game it reads (`OverlayWinProbability`); `/download` over its sample.
 */
defineProps<{
  /** Our side's chance to win, in whole percent. */
  ours: number
}>()
</script>

<template>
  <div class="flex flex-col gap-1.5">
    <p class="flex items-center gap-1 text-[10px] font-semibold uppercase tracking-wider text-dimmed">
      <AppMark class="size-2.5" />
      Win probability
    </p>
    <div class="flex items-end justify-between gap-3">
      <span class="stat-value text-2xl leading-none tabular-nums text-ally">{{ ours }}<span class="text-sm">%</span></span>
      <span class="stat-value text-2xl leading-none tabular-nums text-enemy">{{ 100 - ours }}<span class="text-sm">%</span></span>
    </div>
    <div class="flex h-1 overflow-hidden rounded-full bg-elevated">
      <span class="bg-ally/80 transition-[width] duration-700" :style="{ width: `${ours}%` }" />
      <span class="flex-1 bg-enemy/80" />
    </div>
  </div>
</template>
