<script setup lang="ts">
// The pager under every server-paginated list: "Page X of Y" and the page buttons,
// shown only once the list spans more than one page. A list whose total is counted up
// to a cap passes `capped`, and its page count reads as a lower bound.

const props = defineProps<{
  total: number | null
  pageSize: number
  pending?: boolean
  capped?: boolean
}>()

const page = defineModel<number>('page', { required: true })

const pageCount = computed(() => Math.max(1, Math.ceil((props.total ?? 0) / props.pageSize)))
</script>

<template>
  <div v-if="total !== null && total > pageSize" class="flex items-center justify-between gap-2">
    <p class="text-xs text-muted tabular-nums">
      Page {{ formatNumber(page) }} of {{ formatCappedCount(pageCount, capped) }}
    </p>
    <UPagination
      v-model:page="page"
      :total="total"
      :items-per-page="pageSize"
      :sibling-count="1"
      active-color="primary"
      variant="subtle"
      :disabled="pending"
      show-edges
    />
  </div>
</template>
