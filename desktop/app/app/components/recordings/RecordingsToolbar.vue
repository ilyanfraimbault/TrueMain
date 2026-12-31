<script setup lang="ts">
import type { DropdownMenuItem } from '@nuxt/ui'
import type { LibraryFilters, LibraryGame, LibraryLayout, LibraryResult } from '~/utils/recording-games'
import { getQueueLabel } from '#shared/utils/queues'

/**
 * The Recordings page's toolbar: a search over champions and clip titles, one
 * row per game or every clip side by side, a champion, favourites only, and a
 * "More" menu for queue and result; on the right what is shown. Options list
 * only what the library holds.
 */
const props = defineProps<{
  games: LibraryGame[]
  shown: string
}>()
const filters = defineModel<LibraryFilters>('filters', { required: true })

const { nameOf, portraitOf } = useChampionStatics()

const LAYOUTS: { value: LibraryLayout, label: string }[] = [
  { value: 'games', label: 'By game' },
  { value: 'clips', label: 'All clips' },
]
const RESULTS: { value: LibraryResult, label: string }[] = [
  { value: 'all', label: 'Any result' },
  { value: 'win', label: 'Victories' },
  { value: 'loss', label: 'Defeats' },
]

const set = <K extends keyof LibraryFilters>(key: K, value: LibraryFilters[K]) =>
  (filters.value = { ...filters.value, [key]: value })

const champions = computed(() => {
  const ids = [...new Set(props.games.map(game => game.championId).filter((id): id is number => id !== null))]
  return ids
    .map(id => ({ label: nameOf(id), value: id, avatar: { src: portraitOf(id) ?? undefined, alt: nameOf(id) } }))
    .sort((a, b) => a.label.localeCompare(b.label))
})

const champion = computed({
  get: () => filters.value.championId ?? undefined,
  set: (id: number | undefined | null) => set('championId', id ?? null),
})

const queues = computed(() => {
  const labels = new Map<string, number[]>()
  for (const id of new Set(props.games.map(game => game.queueId))) {
    const label = getQueueLabel(id)
    labels.set(label, [...(labels.get(label) ?? []), id])
  }
  return [...labels.entries()].map(([label, ids]) => ({ label, ids }))
})

function toggleQueue(ids: number[], on: boolean) {
  const rest = filters.value.queues.filter(id => !ids.includes(id))
  set('queues', on ? [...rest, ...ids] : rest)
}

const more = computed<DropdownMenuItem[][]>(() => [
  [
    { label: 'Queue', type: 'label' },
    ...queues.value.map(queue => ({
      label: queue.label,
      type: 'checkbox' as const,
      checked: queue.ids.every(id => filters.value.queues.includes(id)),
      onUpdateChecked: (on: boolean) => toggleQueue(queue.ids, on),
      onSelect: (event: Event) => event.preventDefault(),
    })),
  ],
  [
    { label: 'Result', type: 'label' },
    ...RESULTS.map(result => ({
      label: result.label,
      type: 'checkbox' as const,
      checked: filters.value.result === result.value,
      onUpdateChecked: () => set('result', result.value),
      onSelect: (event: Event) => event.preventDefault(),
    })),
  ],
])

const moreActive = computed(() => filters.value.queues.length + (filters.value.result === 'all' ? 0 : 1))
</script>

<template>
  <div class="flex items-center gap-2">
    <UInput
      :model-value="filters.search"
      icon="i-lucide-search"
      placeholder="Search a champion or a clip"
      size="sm"
      class="w-56"
      @update:model-value="set('search', String($event))"
    />

    <RecordingsSegmented :model-value="filters.layout" :items="LAYOUTS" @update:model-value="set('layout', $event)" />

    <USelectMenu
      v-model="champion"
      :items="champions"
      value-key="value"
      placeholder="Champion"
      :clear="champion !== undefined"
      size="sm"
      class="w-36"
      :search-input="{ placeholder: 'Champion…' }"
    />

    <UButton
      icon="i-lucide-star"
      size="sm"
      :color="filters.favouritesOnly ? 'primary' : 'neutral'"
      :variant="filters.favouritesOnly ? 'soft' : 'outline'"
      :aria-pressed="filters.favouritesOnly"
      aria-label="Favourite clips only"
      title="Favourite clips only"
      @click="set('favouritesOnly', !filters.favouritesOnly)"
    />

    <UDropdownMenu :items="more" :content="{ align: 'start' }">
      <UButton
        icon="i-lucide-list-filter"
        :label="moreActive ? `More · ${moreActive}` : 'More'"
        size="sm"
        :color="moreActive ? 'primary' : 'neutral'"
        :variant="moreActive ? 'soft' : 'outline'"
      />
    </UDropdownMenu>

    <span class="ml-auto shrink-0 text-xs text-muted tabular-nums">{{ shown }}</span>
  </div>
</template>
