<script setup lang="ts">
import { videoOnDisk } from '~/types/recordings'
import type { LibraryGame } from '~/utils/recording-games'
import { formatBytes, gameItem } from '~/utils/recording-library'
import { clipOrigin } from '~/utils/auto-clips'

/**
 * What a game's row unfolds: one large player, then what it can play — the full
 * game, picked from the start, and the player's clips. Once the full game is
 * gone, the first clip still playable stands in for it.
 */
const props = defineProps<{
  game: LibraryGame
  clipId: string | null
  autoplay: boolean
  /** The editor is open over the page: this player stops. */
  editing: boolean
}>()
const emit = defineEmits<{ play: [clipId: string | null], edit: [clipId: string | null] }>()

const { fileSrc, releaseGame } = useRecordings()
const { winProbability, cast } = useGameCurve(toRef(props, 'game'))
const deleting = ref(false)

const recording = computed(() => props.game.recording)
const clip = computed(() => props.game.clips.find(entry => entry.id === props.clipId)
  ?? (recording.value ? null : props.game.clips.find(entry => entry.video.kind !== 'missing') ?? props.game.clips[0] ?? null))
const source = computed(() => clip.value ?? recording.value)
const label = computed(() => (clip.value
  ? { icon: clipOrigin(clip.value).icon, text: clip.value.title }
  : { icon: 'i-lucide-film', text: 'Full game' }))

/** The clips cut from the full game, as bars on its timeline. */
const saved = computed(() => (clip.value ? [] : props.game.clips.map(({ id, startMs, endMs, title }) => ({ id, startMs, endMs, title }))))

const player = ref<{ pause: () => void } | null>(null)
const screen = ref<HTMLElement | null>(null)
/** The clips sit under the player: what was just picked plays in sight. */
watch(() => source.value?.id, async () => {
  await nextTick()
  scrollToElement(screen.value, 'nearest')
})
watch(() => props.editing, (editing) => {
  if (editing) player.value?.pause()
})
</script>

<template>
  <div class="flex flex-col gap-3 border-t border-default p-3">
    <p v-if="recording?.status === 'processing'" class="flex items-center gap-2 rounded-md bg-elevated px-2.5 py-1.5 text-xs text-muted">
      <UIcon name="i-lucide-circle-check" class="size-3.5 shrink-0 text-success" />
      Video ready to watch and edit. The result follows once League publishes the game.
    </p>

    <div v-if="source" ref="screen" class="scroll-my-3">
      <RecapPlayer
        v-if="!clip || videoOnDisk(clip.video)"
        :key="source.id"
        ref="player"
        :src="fileSrc(source.videoPath)"
        :length-ms="source.durationMs"
        :moments="source.moments"
        :poster="fileSrc(source.thumbnailPath)"
        :autoplay="autoplay"
        :saved="saved"
        :win-probability="clip ? null : winProbability"
        :cast="cast"
      >
        <template #label>
          <UIcon :name="label.icon" class="size-3 shrink-0" />
          <span class="truncate">{{ label.text }}</span>
        </template>
      </RecapPlayer>
      <RecordingsYoutubePlayer v-else-if="clip.video.kind === 'youtube'" :clip="clip" />
      <div v-else class="flex aspect-video max-h-[calc(100vh-20rem)] w-full flex-col items-center justify-center gap-2 rounded-lg bg-elevated/60 text-center ring-1 ring-default">
        <UIcon name="i-lucide-file-x" class="size-6 text-dimmed" />
        <p class="text-sm text-muted">This clip's video is no longer on this PC, and it was never published.</p>
      </div>
    </div>

    <section v-if="recording" class="flex flex-col gap-1.5">
      <div class="flex h-7 items-center gap-1.5">
        <h3 class="mr-auto text-xs font-medium text-muted">Full game</h3>
        <UButton
          v-if="recording.kept"
          icon="i-lucide-pin-off"
          label="Stop keeping"
          color="neutral"
          variant="ghost"
          size="xs"
          title="You kept this game out of the disk budget. Click to let the budget delete it when space runs out."
          @click="releaseGame(recording.id)"
        />
        <UButton icon="i-lucide-scissors" label="Edit" color="neutral" variant="outline" size="xs" @click="emit('edit', null)" />
        <UButton icon="i-lucide-trash-2" label="Delete full game" color="error" variant="ghost" size="xs" @click="deleting = true" />
      </div>
      <div class="grid grid-cols-5 gap-2">
        <article class="surface surface-hover relative overflow-hidden rounded-lg">
          <RecordingsThumb :item="gameItem(recording)" />
          <div class="px-2 py-1.5">
            <p class="text-xs font-medium text-highlighted">Full game</p>
            <p class="text-[11px] tabular-nums text-dimmed">{{ formatBytes(recording.sizeBytes) }}</p>
          </div>
          <RecordingsPick label="the full game" :active="!clip" @play="emit('play', null)" />
        </article>
      </div>
      <RecordingsDeleteGame v-model:open="deleting" :game="game" />
    </section>

    <section class="flex flex-col gap-1.5">
      <h3 class="flex h-7 items-center gap-1.5 text-xs font-medium text-muted">
        Your clips
        <span v-if="game.clips.length" class="tabular-nums text-dimmed">{{ game.clips.length }}</span>
      </h3>
      <div v-if="game.clips.length" class="grid grid-cols-5 gap-2">
        <RecordingsClipCard
          v-for="entry in game.clips"
          :key="entry.id"
          :clip="entry"
          :active="entry.id === clip?.id"
          :editable="!!recording"
          @play="emit('play', entry.id)"
          @edit="emit('edit', entry.id)"
        />
      </div>
      <p v-else class="text-xs text-dimmed">No clip from this game yet. Edit the video to cut one.</p>
    </section>
  </div>
</template>
