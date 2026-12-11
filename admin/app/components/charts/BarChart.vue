<script setup lang="ts" generic="TItem extends Record<string, unknown>">
import { Orientation } from '@unovis/ts'
import { computed, nextTick, onBeforeUnmount, useTemplateRef } from 'vue'
import type { BulletLegendItemInterface } from 'vue-chrts/types'
// Imports below are explicit rather than auto-imported: this component is
// mounted directly by the unit tests, which run outside Nuxt and resolve
// neither auto-imported utils nor auto-registered components.
import type { ChartMarker } from '~/utils/deploy-markers'
import ChartTooltip from './ChartTooltip.vue'
import DeployMarkers from './DeployMarkers.vue'

// Thin wrapper over <NcBarChart> that repairs two tooltip defects in vue-chrts.
// Both were verified against 2.1.4 in a browser and both are still present in
// 2.2.1, so upgrading is not the fix:
//
//   1. A STACKED bar chart never shows any values — the box opens empty. Each
//      stacked bar is bound by @unovis/ts to a wrapper object,
//      `{ datum, index, stacked, stackIndex, isEnding }`, but the upstream
//      tooltip looks the category keys up on that wrapper's ROOT and excludes
//      only the wrapper's OLD key names (`_index` / `_stacked` / `_ending`).
//      Nothing matches, so it renders neither title nor rows. Grouped and
//      horizontal bars bind the row itself, which is why they were unaffected.
//
//   2. The FIRST hover on any bar chart shows an empty box. The tooltip trigger
//      mutates a Vue ref and then reads the hidden slot wrapper's `innerHTML`
//      in the same tick — one frame before Vue has flushed that render. Any
//      second mousemove over the same bar fixes it, which is what made the bug
//      look intermittent rather than systematic. This one predates the bar
//      conversion (#1218): the horizontal bar charts already had it.
//
// Repairing all three here rather than at each call site: (1) by rendering the
// tooltip ourselves through the `#tooltip` slot, which is handed the datum and
// renders unconditionally, (2) by replaying one mousemove on the next frame so
// the trigger re-reads the wrapper after Vue has rendered it, and (3) by copying
// the wrapper into the tooltip container when upstream did not.
//
//   3. A STACKED bar chart still shows an EMPTY box even once (1) and (2) are
//      handled, and this one is not about timing. Upstream's trigger returns the
//      hidden slot wrapper's `innerHTML` for the tooltip to copy; on a stacked
//      chart that copy never lands, while the wrapper itself holds exactly the
//      right markup (verified in a browser on 2.2.1: wrapper 916 chars of the
//      hovered bucket's three series, tooltip container 0). The same code path
//      works on grouped and horizontal bars, so it is specific to the stacked
//      trigger. Repaired by doing the copy ourselves once Vue has rendered.
//
// Every admin bar chart goes through this component — never <NcBarChart>
// directly, or it gets all three bugs back.

// Attrs are forwarded to <NcBarChart> explicitly below, so they must not also
// land on the wrapping div.
defineOptions({ inheritAttrs: false })

const props = withDefaults(defineProps<{
  // `data`, `height` and `yAxis` are declared rather than left to `$attrs`
  // because <NcBarChart> requires them: a fall-through attr does not satisfy a
  // required prop at the type level, so the build fails without them.
  data: TItem[]
  height: number
  /** Data keys plotted as bars, one per category. */
  yAxis: (keyof TItem)[]
  categories: Record<string, BulletLegendItemInterface>
  /**
   * Which axis the bars run along. Declared because the tooltip's value
   * formatter depends on it — see `ChartTooltip`.
   */
  orientation?: Orientation
  xFormatter?: (value: number | Date) => string
  yFormatter?: (value: number | Date) => string
  /**
   * Builds the tooltip title from the hovered row. `any` is deliberate, not
   * laziness: function parameters are contravariant under `strictFunctionTypes`,
   * so widening this to `Record<string, unknown>` makes the shared
   * `labelTooltipTitle(d: { label: string })` unassignable — measured at 12
   * errors, one per call site.
   */
  tooltipTitleFormatter?: (row: any) => string | number
  /** Deploy markers (#2297), by row index, on a vertical time chart; see `DeployMarkers`. */
  markers?: readonly ChartMarker[]
  /** Draws a skeleton of the chart's height instead, like `<ChartsAreaChart>`. */
  loading?: boolean
  /** What an empty `data` reads, in a box of the chart's height. */
  emptyMessage?: string
}>(), {
  loading: false,
  emptyMessage: 'No data available',
})

// A horizontal chart reads first-at-top (#2728). Call sites hand their top-N in reading
// order, largest first, but @unovis/ts puts index 0 at the BOTTOM of a horizontal chart's
// category axis, so every top-N drew its leader last. The rows are reversed once here, and
// the index -> label lookup with them, so no call site has to know. The tooltip is
// unaffected: it reads the hovered row itself, never its index.
const horizontal = computed(() => props.orientation === Orientation.Horizontal)
const plottedData = computed(() => horizontal.value ? [...props.data].reverse() : props.data)
const plottedYFormatter = computed(() => {
  const format = props.yFormatter
  if (!horizontal.value || !format) {
    return format
  }
  const last = props.data.length - 1
  return (tick: number | Date) => format(last - Number(tick))
})

// See (2) above. The capture phase is required, not a preference: the upstream
// handler calls `stopPropagation()` as soon as a trigger matches, so a listener
// on the bubbling phase would never run at all.
//
// What gets replayed is the LATEST pointer position, not the one that scheduled
// the frame. A pointer crossing several bars inside a single frame would
// otherwise be re-announced at the first bar it touched, painting that bar's
// values next to a cursor that has already moved on — a wrong tooltip, which is
// worse than the empty one this repairs.
//
// `dispatching` is what keeps the replayed event — which re-enters this very
// handler — from scheduling a replay of its own. It is set only around the
// dispatch, which is synchronous, so a real mousemove arriving inside the frame
// still updates `pendingMove` instead of being swallowed. (`event.isTrusted`
// would read as the obvious discriminator and is not one: every event a test
// dispatches is untrusted too.)
const chartRoot = useTemplateRef<HTMLElement>('chartRoot')

let pendingMove: MouseEvent | null = null
let frameHandle: number | null = null
let dispatching = false
function replayMouseMove(event: MouseEvent) {
  if (dispatching) {
    return
  }
  pendingMove = event
  if (frameHandle !== null) {
    return
  }
  frameHandle = requestAnimationFrame(() => {
    frameHandle = null
    const latest = pendingMove
    pendingMove = null
    if (!latest || !(latest.target instanceof Element)) {
      return
    }
    dispatching = true
    try {
      latest.target.dispatchEvent(new MouseEvent('mousemove', {
        bubbles: true,
        clientX: latest.clientX,
        clientY: latest.clientY,
      }))
    }
    finally {
      dispatching = false
    }
    // After the dispatch: upstream has re-read the wrapper by now for the chart
    // shapes where that works, so this only has anything to do on a stacked one.
    nextTick(copySlotIntoTooltip)
  })
}

/**
 * Drop a frame that has not run yet. Needed in two places.
 *
 * On MOUSELEAVE it is a correctness fix, not tidiness: a pointer that leaves
 * within a frame of its last move would have the tooltip hidden by upstream's
 * own `mouseleave`, and then re-shown by our replay a few milliseconds later —
 * stuck open over a chart the pointer has left, with no further event coming to
 * hide it again.
 *
 * On UNMOUNT it is tidiness: the dispatch would find no listeners in a detached
 * tree, but holding the event and its element until the frame runs is pointless.
 */
function cancelReplay() {
  if (frameHandle !== null) {
    cancelAnimationFrame(frameHandle)
    frameHandle = null
  }
  pendingMove = null
}

onBeforeUnmount(cancelReplay)

/*
 * See (3) above. Runs after the replay, on the tick where Vue has rendered the
 * slot, and copies the wrapper's markup into the tooltip container whenever the
 * two have diverged.
 *
 * Both elements are found by their upstream shapes: the container is the
 * Emotion-suffixed "-tooltip" element (`label: tooltip` in @unovis/ts
 * `components/tooltip/style.js`), the source is vue-chrts' `<div ref="slotWrapper"
 * style="display: none">` — the only inline-hidden div this wrapper owns, since
 * it wraps exactly one chart. If an upgrade renames or restyles either, the
 * query returns null and this quietly does nothing: the tooltip goes back to
 * whatever upstream renders, which is the behaviour without this repair, never
 * a crash.
 *
 * Writing `innerHTML` from a sibling node in the same document is not an
 * injection surface: the markup is what OUR `ChartTooltip` just rendered
 * through Vue, already escaped, never a string built from data.
 */
function copySlotIntoTooltip() {
  const root = chartRoot.value
  if (!root) {
    return
  }
  const tooltip = root.querySelector('[class*="-tooltip"]')
  const slotWrapper = root.querySelector('div[style*="display: none"]')
  if (!tooltip || !slotWrapper) {
    return
  }
  // An empty wrapper means no bar is hovered; leaving the container alone lets
  // upstream hide it on its own terms rather than blanking it from under it.
  if (slotWrapper.innerHTML && tooltip.innerHTML !== slotWrapper.innerHTML) {
    tooltip.innerHTML = slotWrapper.innerHTML
  }
}
</script>

<template>
  <USkeleton v-if="loading" class="w-full" :style="{ height: `${height}px` }" />
  <div
    v-else-if="data.length === 0"
    class="flex items-center justify-center px-4 text-center text-sm text-muted"
    :style="{ height: `${height}px` }"
  >
    {{ emptyMessage }}
  </div>
  <div
    v-else
    ref="chartRoot"
    class="relative"
    @mousemove.capture="replayMouseMove"
    @mouseleave="cancelReplay"
  >
    <NcBarChart
      v-bind="$attrs"
      :data="plottedData"
      :height="height"
      :y-axis="yAxis"
      :categories="categories"
      :orientation="orientation"
      :x-formatter="xFormatter"
      :y-formatter="plottedYFormatter"
      :tooltip-title-formatter="tooltipTitleFormatter"
    >
      <template #tooltip="{ values }">
        <ChartTooltip
          :values="values"
          :categories="categories"
          :orientation="orientation"
          :x-formatter="xFormatter"
          :y-formatter="yFormatter"
          :title-formatter="tooltipTitleFormatter"
        />
      </template>
    </NcBarChart>
    <DeployMarkers v-if="markers?.length" :markers="markers" />
  </div>
</template>
