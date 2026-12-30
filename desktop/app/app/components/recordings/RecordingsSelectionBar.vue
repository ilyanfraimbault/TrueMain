<script setup lang="ts">
import type { LibraryItem } from '~/utils/recording-library'
import { bulkDeleteText, bulkFavouriteText } from '~/utils/recording-selection'

/**
 * The Recordings page's selection mode, pinned under the list: how many full
 * games or clips are picked, select all / clear, Done, favourite the clips (or
 * the reverse once all are), and Delete behind one confirmation. Escape leaves
 * the mode, unless the confirmation is open.
 */
const props = defineProps<{
  /** What is selected among what is shown — exactly what Delete removes. */
  items: Pick<LibraryItem, 'kind' | 'id' | 'video' | 'favorite'>[]
  /** How many could be. */
  total: number
  /** Clips are picked: only they have favourites. */
  clips?: boolean
}>()
const emit = defineEmits<{ selectAll: [], clear: [], done: [], favourite: [], delete: [] }>()

const confirming = ref(false)
const count = computed(() => props.items.length)
const confirmText = computed(() => bulkDeleteText(props.items))
const favouriteText = computed(() => bulkFavouriteText(props.items))

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape' && !confirming.value && !event.defaultPrevented) emit('done')
}
onMounted(() => window.addEventListener('keydown', onKeydown))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown))
</script>

<template>
  <div class="sticky bottom-0 z-20 mt-auto flex shrink-0 items-center gap-2 rounded-lg border border-default bg-elevated px-3 py-2 shadow-lg">
    <span class="text-sm font-medium text-highlighted tabular-nums">{{ count }} selected</span>
    <UButton
      v-if="count < total"
      label="Select all"
      color="neutral"
      variant="ghost"
      size="sm"
      @click="emit('selectAll')"
    />
    <UButton
      v-if="count"
      label="Clear"
      color="neutral"
      variant="ghost"
      size="sm"
      @click="emit('clear')"
    />

    <div class="ml-auto flex items-center gap-2">
      <UButton label="Done" color="neutral" variant="ghost" size="sm" @click="emit('done')" />
      <UButton
        v-if="clips"
        :label="favouriteText.label"
        :icon="favouriteText.favorite ? 'i-lucide-star' : 'i-lucide-star-off'"
        color="neutral"
        variant="outline"
        size="sm"
        :disabled="!count"
        @click="emit('favourite')"
      />
      <UButton
        :label="count ? `Delete (${count})` : 'Delete'"
        icon="i-lucide-trash-2"
        color="error"
        variant="soft"
        size="sm"
        :disabled="!count"
        @click="confirming = true"
      />
    </div>

    <RecordingsConfirm
      v-model:open="confirming"
      :title="confirmText.title"
      :description="confirmText.description"
      :confirm-label="confirmText.label"
      @confirm="emit('delete')"
    />
  </div>
</template>
