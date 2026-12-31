<script setup lang="ts">
/**
 * The editor over the Recordings page, in a dialog that leaves only a margin of
 * the window: the full game on its timeline, where its clips are cut
 * (`RecordingsEditorBody`). Closing keeps the ranges not saved yet.
 */
import type { GameRecording } from '~/types/recordings'
import type { LibraryGame } from '~/utils/recording-games'

defineProps<{
  game: LibraryGame
  recording: GameRecording
  /** Open on this clip's range, ready to move. */
  clipId: string | null
}>()
const emit = defineEmits<{ closed: [] }>()

const open = ref(true)
const body = ref<{ leaveFullscreen: () => boolean } | null>(null)

const content = {
  // On the dialog itself rather than its first button, which Space would press instead of playing.
  onOpenAutoFocus: (event: Event) => {
    event.preventDefault()
    ;(event.target as HTMLElement | null)?.focus()
  },
  // Esc leaves full screen or a name being typed first.
  onEscapeKeyDown: (event: KeyboardEvent) => {
    const field = document.activeElement
    if (body.value?.leaveFullscreen()) event.preventDefault()
    else if (field instanceof HTMLInputElement) {
      event.preventDefault()
      field.blur()
    }
  },
  // Only the page dimmed around it closes it: a toast is outside too.
  onInteractOutside: (event: CustomEvent<{ originalEvent: Event }>) => {
    const target = event.detail.originalEvent.target
    if (!(target instanceof Element && target.closest('[data-slot="overlay"]'))) event.preventDefault()
  },
}
</script>

<template>
  <!-- Not centred with a transform: the player's full screen is `fixed`, which one would pin to the dialog. -->
  <UModal
    v-model:open="open"
    title="Edit the recording"
    fullscreen
    :content="content"
    :ui="{ content: 'inset-3 gap-3 divide-y-0 overflow-hidden rounded-xl p-3.5 shadow-lg ring ring-default' }"
    @after:leave="emit('closed')"
  >
    <template #content>
      <RecordingsEditorBody ref="body" :game="game" :recording="recording" :clip-id="clipId" @close="open = false" />
    </template>
  </UModal>
</template>
