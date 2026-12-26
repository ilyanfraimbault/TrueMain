<script setup lang="ts" generic="TItem extends Record<string, unknown>">
import type { axisFormatter, BulletLegendItemInterface } from 'nuxt-charts/types'

// The site's area chart: the rose-gold palette and a fixed-height container
// around the upstream chart, with `gradientStops` so callers can flatten or
// fade the fill without dropping back to the upstream component directly. The
// upstream chart is referenced as <NcAreaChart> (see `nuxtCharts.prefix` in
// nuxt.config.ts) to avoid self-resolving against this wrapper's own
// auto-imported name.

interface Props {
  data: TItem[]
  categories: Record<string, BulletLegendItemInterface>
  height?: number
  xFormatter?: axisFormatter
  yFormatter?: axisFormatter
  xExplicitTicks?: (number | string | Date)[]
  yGridLine?: boolean
  yDomain?: [number | undefined, number | undefined]
  hideLegend?: boolean
  gradientStops?: Array<{ offset: string, stopOpacity: number }>
}

const props = withDefaults(defineProps<Props>(), {
  height: 240,
  yGridLine: true,
  xFormatter: undefined,
  yFormatter: undefined,
  xExplicitTicks: undefined,
  yDomain: undefined,
  gradientStops: undefined,
})

defineSlots<{
  tooltip?(props: { values: TItem | undefined }): unknown
}>()

const resolvedCategories = computed(() => {
  const out: Record<string, BulletLegendItemInterface> = {}
  Object.keys(props.categories).forEach((key, i) => {
    const cat = props.categories[key]!
    out[key] = { ...cat, color: cat.color ?? defaultSeriesColor(i) }
  })
  return out
})
</script>

<template>
  <div
    :style="{ height: `${height}px` }"
    class="relative w-full"
  >
    <ClientOnly>
      <NcAreaChart
        :data="data"
        :categories="resolvedCategories"
        :height="height"
        :x-formatter="xFormatter"
        :x-explicit-ticks="xExplicitTicks"
        :y-formatter="yFormatter"
        :line-width="2"
        :y-grid-line="yGridLine"
        :y-domain="yDomain"
        :hide-legend="hideLegend"
        :gradient-stops="gradientStops"
      >
        <template v-if="$slots.tooltip" #tooltip="{ values }">
          <slot name="tooltip" :values="(values as TItem | undefined)" />
        </template>
      </NcAreaChart>
      <template #fallback>
        <USkeleton class="absolute inset-0 size-full" />
      </template>
    </ClientOnly>
  </div>
</template>
