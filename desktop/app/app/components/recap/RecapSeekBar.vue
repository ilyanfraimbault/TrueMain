<script setup lang="ts">
import { formatClock } from '#common/utils/recording-moments'

/** A game row's player's seek bar: a click or a drag moves the video. The arrow keys are the player's. */
const props = defineProps<{ lengthMs: number, currentMs: number }>()
const emit = defineEmits<{ seek: [ms: number] }>()

const track = ref<HTMLElement | null>(null)
const dragging = ref(false)
const share = computed(() => (props.lengthMs ? Math.min(1, props.currentMs / props.lengthMs) * 100 : 0))

function seekTo(event: PointerEvent) {
  const box = track.value?.getBoundingClientRect()
  if (!box?.width) return
  emit('seek', Math.min(1, Math.max(0, (event.clientX - box.left) / box.width)) * props.lengthMs)
}
function onDown(event: PointerEvent) {
  if (event.button !== 0) return
  ;(event.currentTarget as HTMLElement).setPointerCapture(event.pointerId)
  dragging.value = true
  seekTo(event)
}
</script>

<template>
  <div
    ref="track"
    role="slider"
    tabindex="0"
    aria-label="Position in the video"
    aria-valuemin="0"
    :aria-valuemax="Math.round(lengthMs / 1000)"
    :aria-valuenow="Math.round(currentMs / 1000)"
    :aria-valuetext="formatClock(currentMs)"
    class="focus-ring group flex h-3 w-full cursor-pointer touch-none items-center rounded-full"
    @pointerdown="onDown"
    @pointermove="dragging && seekTo($event)"
    @pointerup="dragging = false"
    @pointercancel="dragging = false"
  >
    <div class="relative h-1 w-full rounded-full bg-accented">
      <div class="absolute inset-y-0 left-0 rounded-full bg-primary" :style="{ width: `${share}%` }" />
      <span class="absolute top-1/2 size-3 -translate-1/2 rounded-full bg-inverted" :style="{ left: `${share}%` }" />
    </div>
  </div>
</template>
