<script setup lang="ts">
// A categorical top-N (#1218): one series, one horizontal bar per label, first at the
// top, the label on the left axis and the value along the bottom. The set-up every
// ranked chart of the portal repeated — categories, height growing with the rows, the
// index -> label lookup, the tooltip title, `horizontalBarProps` — held once, on top of
// `<ChartsBarChart>` and its tooltip repairs.

const props = withDefaults(defineProps<{
  /** In reading order, largest first. */
  rows: { label: string, value: number }[]
  /** The series name the tooltip prints. */
  name: string
  color?: string
  /** The widest left-axis label expected, in px (`horizontalBarProps`). */
  labelWidth: number
  /** The chart's height: `step` px per bar, never under `min` (`barChartHeight`). */
  size?: { min: number, step: number }
  valueFormatter?: (value: number | Date) => string
  loading?: boolean
  emptyMessage?: string
}>(), {
  color: CHART_PRIMARY,
  size: () => ({ min: 240, step: 30 }),
  valueFormatter: formatNumber,
  loading: false,
  emptyMessage: 'No data available',
})

const categories = computed(() => ({ value: { name: props.name, color: props.color } }))
const height = computed(() => barChartHeight(props.rows.length, props.size))
const labelFormatter = computed(() => indexLabelFormatter(props.rows, row => row.label))
</script>

<template>
  <ChartsBarChart
    :data="rows"
    :height="height"
    :categories="categories"
    :y-axis="['value']"
    :y-num-ticks="rows.length"
    :x-formatter="valueFormatter"
    :y-formatter="labelFormatter"
    :tooltip-title-formatter="labelTooltipTitle"
    :loading="loading"
    :empty-message="emptyMessage"
    v-bind="horizontalBarProps(labelWidth)"
  />
</template>
