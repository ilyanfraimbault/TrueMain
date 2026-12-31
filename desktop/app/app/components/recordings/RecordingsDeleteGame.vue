<script setup lang="ts">
import type { LibraryGame } from '~/utils/recording-games'
import { countLabel } from '~/utils/recording-library'

/** Asks before deleting a game's full video, saying what stays: the clips are files of their own. */
const props = defineProps<{ game: LibraryGame }>()
const open = defineModel<boolean>('open', { default: false })
const emit = defineEmits<{ deleted: [] }>()

const { deleteRecording } = useRecordings()

const description = computed(() => {
  const count = props.game.clips.length
  if (!count) return 'Its video is removed from your disk. Save the clips you want first: they are cut from it.'
  return `Its video is removed from your disk. Your ${countLabel(count, 'clip')} from it ${count === 1 ? 'stays' : 'stay'}.`
})

async function remove() {
  const id = props.game.recording?.id
  if (id && await deleteRecording(id)) emit('deleted')
}
</script>

<template>
  <RecordingsConfirm
    v-model:open="open"
    title="Delete the full game?"
    :description="description"
    confirm-label="Delete full game"
    @confirm="remove"
  />
</template>
