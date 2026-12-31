<script setup lang="ts">
import type { DropdownMenuItem } from '@nuxt/ui'
import { type Clip, videoOnDisk, youtubeUrl } from '~/types/recordings'
import { clipDeleteDescription, clipItem, revealLabel } from '~/utils/recording-library'
import { clipOrigin } from '~/utils/auto-clips'
import { formatClock } from '#common/utils/recording-moments'

/**
 * One of the player's clips: a click plays it, and what else can be done with
 * it shows over the picture — its range in the editor, its favourite, and a menu
 * that renames it in place, publishes it on YouTube, shows its file and deletes
 * it. In the page's selection mode the card only picks the clip.
 */
const props = defineProps<{
  clip: Clip
  /** It is what the row plays. */
  active?: boolean
  /** Its full game is still there to cut it again from. */
  editable?: boolean
  /** Listed away from its game: the card shows the champion. */
  standalone?: boolean
  selectable?: boolean
  selected?: boolean
}>()
const emit = defineEmits<{ play: [], edit: [], toggle: [range: boolean] }>()

const { updateClip, deleteClip, reveal } = useRecordings()
const { openVideo } = useClipPublish()

const item = computed(() => clipItem(props.clip))
const origin = computed(() => clipOrigin(props.clip))
const url = computed(() => youtubeUrl(props.clip.video))
const onDisk = computed(() => videoOnDisk(props.clip.video))

const confirming = ref(false)
const publishing = ref(false)
const freeing = ref(false)

const renaming = ref(false)
const title = ref('')
function startRename() {
  title.value = props.clip.title
  renaming.value = true
}
function commitRename() {
  if (!renaming.value) return
  renaming.value = false
  const next = title.value.trim()
  if (next && next !== props.clip.title) void updateClip(props.clip.id, { title: next })
}

const menu = computed<DropdownMenuItem[][]>(() => [
  [
    { label: 'Rename', icon: 'i-lucide-pencil', onSelect: startRename },
    ...(onDisk.value ? [{ label: revealLabel(), icon: 'i-lucide-folder-open', onSelect: () => void reveal(props.clip.videoPath) }] : []),
  ],
  [
    ...(onDisk.value ? [{ label: 'Publish on YouTube', icon: 'i-lucide-youtube', onSelect: () => (publishing.value = true) }] : []),
    ...(url.value ? [{ label: 'Watch on YouTube', icon: 'i-lucide-external-link', onSelect: () => void openVideo(props.clip.id) }] : []),
    ...(props.clip.video.kind === 'both' ? [{ label: 'Remove from this PC', icon: 'i-lucide-hard-drive-download', onSelect: () => (freeing.value = true) }] : []),
  ],
  [{ label: 'Delete clip', icon: 'i-lucide-trash-2', color: 'error', onSelect: () => (confirming.value = true) }],
])

const OVER = 'bg-black/70 text-white hover:bg-black/85'
</script>

<template>
  <article class="group surface surface-hover relative overflow-hidden rounded-lg">
    <RecordingsThumb :item="item" />
    <div class="flex items-center gap-2 px-2 py-1.5">
      <ChampionPortrait v-if="standalone" :champion-id="clip.championId" size="sm" class="size-7! rounded-md!" />
      <div class="min-w-0 flex-1">
        <!-- Focused late: the menu it is opened from gives the focus back to its button as it closes. -->
        <UInput
          v-if="renaming"
          v-model="title"
          autofocus
          :autofocus-delay="50"
          size="xs"
          :maxlength="80"
          class="relative z-10 w-full"
          aria-label="Clip name"
          @keydown.enter="commitRename"
          @keydown.esc.stop="renaming = false"
          @blur="commitRename"
        />
        <template v-else>
          <p class="truncate text-xs font-medium text-highlighted" :title="clip.title">{{ clip.title }}</p>
          <p class="flex items-center gap-1.5 text-[11px] tabular-nums text-dimmed">
            <UIcon :name="origin.icon" class="size-3 shrink-0 text-primary" :title="origin.label" />
            at {{ formatClock(clip.startMs) }}
            <UIcon v-if="clip.video.kind === 'both'" name="i-lucide-youtube" class="size-3 shrink-0 text-muted" title="Published on YouTube" />
          </p>
        </template>
      </div>
    </div>

    <RecordingsPick
      :label="clip.title"
      :active="active"
      :selectable="selectable"
      :selected="selected"
      @play="emit('play')"
      @toggle="emit('toggle', $event)"
    />

    <div
      v-if="!selectable"
      class="absolute right-1.5 top-1.5 flex gap-1 opacity-0 transition-opacity group-hover:opacity-100 group-focus-within:opacity-100 has-data-[state=open]:opacity-100"
    >
      <UButton
        v-if="editable && !url"
        icon="i-lucide-scissors"
        color="neutral"
        variant="solid"
        size="xs"
        :class="OVER"
        aria-label="Edit this clip"
        title="Edit this clip"
        @click="emit('edit')"
      />
      <UButton
        icon="i-lucide-star"
        color="neutral"
        variant="solid"
        size="xs"
        :class="[OVER, clip.favorite && 'text-gold']"
        :aria-pressed="clip.favorite"
        :aria-label="clip.favorite ? 'Remove from favourites' : 'Add to favourites'"
        :title="clip.favorite ? 'Remove from favourites' : 'Add to favourites'"
        @click="updateClip(clip.id, { favorite: !clip.favorite })"
      />
      <UDropdownMenu :items="menu" :content="{ align: 'end' }">
        <UButton icon="i-lucide-ellipsis-vertical" color="neutral" variant="solid" size="xs" :class="OVER" aria-label="More actions" />
      </UDropdownMenu>
    </div>

    <RecordingsPublish v-model:open="publishing" :clip="clip" />
    <RecordingsDeleteVideo v-model:open="freeing" :clip="clip" />
    <RecordingsConfirm
      v-model:open="confirming"
      title="Delete this clip?"
      :description="clipDeleteDescription(clip.title, clip.video)"
      confirm-label="Delete clip"
      @confirm="deleteClip(clip.id)"
    />
  </article>
</template>
