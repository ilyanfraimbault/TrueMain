<script setup lang="ts">
import type { ButtonProps } from '@nuxt/ui'

/**
 * The directory's and the tier list's empty answer (#2723): an empty slice is a
 * correct answer, not an error (#1669), but it is usually a filter the reader
 * set — so it says which one is the likely cause and offers to drop it. The
 * common case is a champion filtered on a lane it is not listed on: a champion
 * appears on at most its two dominant lanes (#1082).
 */
const props = defineProps<{
  /** A paginated list: dropping a filter anchors back on page 1, like the filter row does. */
  paginated?: boolean
}>()

const { filters, setFilter } = useChampionFilters()
const filterChampionId = useRouteQueryChampionId()

const hasPosition = computed(() => Boolean(filters.value.position))
const hasChampion = computed(() => filterChampionId.value !== null)

const description = computed(() => hasPosition.value && hasChampion.value
  ? 'This champion is not listed on this lane — a champion appears on its two main lanes at most.'
  : 'No champions match these filters.')

function clear(updates: Parameters<typeof setFilter>[0]) {
  void setFilter(updates, { resetPage: props.paginated })
}

const actions = computed<ButtonProps[]>(() => [
  ...(hasPosition.value
    ? [{ label: 'All lanes', icon: 'i-lucide-layers', color: 'neutral' as const, variant: 'subtle' as const, onClick: () => clear({ position: null }) }]
    : []),
  ...(hasChampion.value
    ? [{ label: 'Clear the champion', icon: 'i-lucide-x', color: 'neutral' as const, variant: 'subtle' as const, onClick: () => clear({ championId: null }) }]
    : []),
])
</script>

<template>
  <UEmpty
    size="sm"
    icon="i-lucide-filter-x"
    :description="description"
    :actions="actions"
  />
</template>
