<script setup lang="ts">
import { championListStatus } from '#common/utils/champion-list-status'

// The champion lists' result line (#2752): the row count the filters leave and,
// on the paginated directory, the page. An `<output>` — a `role="status"` live
// region — so a filter, sort or page change, a `router.replace` that keeps focus
// in the control, is announced once its rows land. It stays mounted while the text
// changes: a live region added together with its text is not read.
const props = defineProps<{
  /** Rows matching the filters; `null` while unknown. */
  total: number | null
  page?: number
  pageSize?: number
}>()

const text = computed(() => championListStatus(props))
</script>

<template>
  <output class="block min-h-4 text-xs text-muted tabular-nums">
    {{ text }}
  </output>
</template>
