<script setup lang="ts">
import type { LibraryItem } from '~/utils/recording-library'
import { formatRelativeTime } from '#common/utils/relative-time'
import { formatClock } from '#common/utils/recording-moments'

/**
 * A card's 16:9 picture (`RecordingsStill`) with its length at its bottom right,
 * and, where the game is not already named around it (`dated`), how long ago
 * it was played.
 */
const props = defineProps<{ item: LibraryItem, dated?: boolean }>()

const ago = computed(() => formatRelativeTime(new Date(props.item.atMs).toISOString()))
</script>

<template>
  <div class="relative aspect-video overflow-hidden bg-ink-900">
    <RecordingsStill :thumbnail-path="item.thumbnailPath" :champion-id="item.championId" />

    <span
      v-if="item.favorite"
      class="absolute left-1.5 top-1.5 flex size-5 items-center justify-center rounded-md bg-black/70"
      :class="!dated && 'group-hover:hidden'"
    >
      <UIcon name="i-lucide-star" class="size-3 text-gold" />
    </span>

    <span
      v-if="item.video.kind === 'youtube'"
      class="absolute bottom-1.5 left-1.5 flex items-center gap-1 rounded bg-black/70 px-1.5 py-0.5 text-[11px] font-medium text-highlighted"
      title="Its video is no longer on this PC: it plays from YouTube"
    >
      <UIcon name="i-lucide-youtube" class="size-3" />
      On YouTube
    </span>
    <span
      v-else-if="item.video.kind === 'missing'"
      class="absolute bottom-1.5 left-1.5 flex items-center gap-1 rounded bg-black/70 px-1.5 py-0.5 text-[11px] font-medium text-muted"
      title="Its video was deleted from this PC and never published"
    >
      <UIcon name="i-lucide-file-x" class="size-3" />
      Video missing
    </span>

    <div class="absolute bottom-1.5 right-1.5 flex items-center gap-1 text-[11px] font-medium tabular-nums">
      <span v-if="dated" class="rounded bg-black/70 px-1.5 py-0.5 text-muted">{{ ago }}</span>
      <span v-if="item.durationMs !== null" class="rounded bg-black/70 px-1.5 py-0.5 text-highlighted">{{ formatClock(item.durationMs) }}</span>
    </div>
  </div>
</template>
