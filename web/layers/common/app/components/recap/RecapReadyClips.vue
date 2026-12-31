<script setup lang="ts">
import type { ReadyClipRow } from '#common/utils/recording-moments'
import { formatClock } from '#common/utils/recording-moments'

/**
 * The plays the app proposes as clips: a look at the range, then one click puts
 * it among the player's clips. The picture is the host's, through the slot.
 */
const props = withDefaults(defineProps<{ clips: ReadyClipRow[], empty?: string }>(), { empty: 'No play to add from this game.' })
const left = computed(() => props.clips.filter(clip => !clip.added).length)
const emit = defineEmits<{ play: [key: string], add: [key: string] }>()
defineSlots<{ still?: (props: { clip: ReadyClipRow }) => unknown }>()
</script>

<template>
  <section class="flex flex-col gap-1">
    <h3 class="stat-label px-1">Ready to add<template v-if="left"> · {{ left }}</template></h3>
    <p v-if="!clips.length" class="px-1 text-xs leading-relaxed text-muted">{{ empty }}</p>
    <ul v-else class="flex flex-col">
      <li v-for="clip in clips" :key="clip.key" class="flex items-center gap-1 rounded-md pr-1 transition-colors hover:bg-accented">
        <button
          type="button"
          class="focus-ring flex min-w-0 flex-1 items-center gap-2 rounded-md p-1 text-left"
          :title="`Play ${clip.title}`"
          @click="emit('play', clip.key)"
        >
          <span class="relative flex h-9 w-16 shrink-0 items-center justify-center overflow-hidden rounded bg-ink-900">
            <slot name="still" :clip="clip" />
            <UIcon name="i-lucide-play" class="absolute size-3.5 text-white drop-shadow" />
          </span>
          <span class="min-w-0 leading-tight">
            <span class="block truncate text-xs font-medium text-highlighted">{{ clip.title }}</span>
            <span class="text-[11px] tabular-nums text-dimmed">{{ formatClock(clip.startMs) }} · {{ formatClock(clip.endMs - clip.startMs) }}</span>
          </span>
        </button>
        <span v-if="clip.added" class="flex p-1 text-success" title="In your clips">
          <UIcon name="i-lucide-check" class="size-4" />
          <span class="sr-only">In your clips</span>
        </span>
        <UButton
          v-else
          icon="i-lucide-plus"
          color="neutral"
          variant="ghost"
          size="xs"
          :loading="clip.saving"
          :aria-label="`Add ${clip.title} to your clips`"
          title="Add to your clips"
          @click="emit('add', clip.key)"
        />
      </li>
    </ul>
  </section>
</template>
