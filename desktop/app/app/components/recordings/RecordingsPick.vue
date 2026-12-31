<script setup lang="ts">
/**
 * A card of the Recordings page as one button over its whole surface: it plays
 * the card's video or, in selection mode, picks the card. A click with the mouse gives
 * the focus back, so Space goes on driving the video rather than the card.
 */
defineProps<{ label: string, active?: boolean, selectable?: boolean, selected?: boolean }>()
const emit = defineEmits<{ play: [], toggle: [range: boolean] }>()

function onClick(event: MouseEvent, selectable?: boolean) {
  if (event.detail > 0) (event.currentTarget as HTMLElement).blur()
  if (selectable) emit('toggle', event.shiftKey)
  else emit('play')
}
</script>

<template>
  <button
    type="button"
    class="focus-ring focus-ring-inset absolute inset-0 rounded-lg"
    :class="(selectable ? selected : active) && 'ring-2 ring-inset ring-primary'"
    :aria-pressed="selectable ? selected : active"
    :aria-label="selectable ? `Select ${label}` : `Play ${label}`"
    @click="onClick($event, selectable)"
    @keydown.space.stop
  >
    <RecordingsTick v-if="selectable" :selected="selected" class="absolute right-1.5 top-1.5" />
  </button>
</template>
