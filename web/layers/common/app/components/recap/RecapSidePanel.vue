<script setup lang="ts">
import type { Moment, ReadyClipRow } from '#common/utils/recording-moments'
import type { RecapTurningPoint } from '#common/utils/recording-curve'
import { formatClock } from '#common/utils/recording-moments'

/**
 * Beside the editor's video: the clips — those being cut, each named and saved
 * on its own (or all at once), then those already saved from this game — the
 * game's moments, the plays the app proposes as clips above them, and, when the
 * game has a win-probability curve, its turning points. The app hands its clips
 * over as rows; `/download` its sample's.
 */
const props = defineProps<{
  drafts: { key: string, title: string, startMs: number, endMs: number, saving: boolean, replaces?: string }[]
  selected: string | null
  saved: {
    id: string
    title: string
    favorite: boolean
    durationMs: number
    /** Where it came from: marked in game, proposed by the app, or cut by hand. */
    origin: { icon: string, label: string }
    /** Its file is on this computer: its range can be moved on the timeline. */
    adjustable: boolean
  }[]
  moments: Moment[]
  currentMs: number
  turningPoints?: RecapTurningPoint[]
  /** The plays proposed as clips; absent where none are ever proposed. */
  ready?: ReadyClipRow[]
  /** Said in their place while there are none. */
  readyEmpty?: string
}>()
defineSlots<{ still?: (props: { clip: ReadyClipRow }) => unknown }>()
const emit = defineEmits<{
  select: [key: string]
  rename: [key: string, title: string]
  preview: [key: string]
  remove: [key: string]
  save: [key: string]
  saveAll: []
  /** Play a saved clip's range in the game. */
  play: [id: string]
  /** Play a proposed clip's range. */
  playReady: [key: string]
  /** Save a proposed clip as one of the player's. */
  addReady: [key: string]
  /** A saved clip's range back on the timeline, to move its ends. */
  adjust: [id: string]
  jump: [moment: Pick<Moment, 'videoMs'>]
}>()

const tab = ref<'clips' | 'moments' | 'turning'>('clips')
const tabs = computed(() => [
  { label: 'Clips', value: 'clips', badge: props.drafts.length + props.saved.length || undefined },
  { label: 'Moments', value: 'moments', badge: props.moments.length || undefined },
  // "Swings": three tabs share the panel's narrow width; the list is titled in full.
  ...(props.turningPoints?.length ? [{ label: 'Swings', value: 'turning' }] : []),
])
// A game whose curve goes away (its data no longer reads) leaves no empty tab open.
watch(() => props.turningPoints?.length, (count) => {
  if (tab.value === 'turning' && !count) tab.value = 'clips'
})
const savingAny = computed(() => props.drafts.some(draft => draft.saving))
</script>

<template>
  <aside class="flex min-h-0 flex-col gap-2">
    <UTabs v-model="tab" :items="tabs" :content="false" size="xs" variant="link" class="shrink-0" />

    <div v-if="tab === 'clips'" class="flex min-h-0 flex-1 flex-col gap-2 overflow-y-auto pr-1">
      <p v-if="!drafts.length" class="rounded-lg bg-elevated p-3 text-xs leading-relaxed text-muted">
        Drag across the timeline to cut a clip, or press <UKbd value="I" size="sm" /> and <UKbd value="O" size="sm" /> at the
        playhead. Cut as many as you like: each is saved as its own video.
      </p>
      <RecapDraftRow
        v-for="draft in drafts"
        :key="draft.key"
        :draft="draft"
        :selected="draft.key === selected"
        @select="emit('select', draft.key)"
        @rename="title => emit('rename', draft.key, title)"
        @preview="emit('preview', draft.key)"
        @remove="emit('remove', draft.key)"
        @save="emit('save', draft.key)"
      />
      <UButton
        v-if="drafts.length > 1"
        :label="`Save all ${drafts.length}`"
        icon="i-lucide-save-all"
        variant="soft"
        size="sm"
        block
        :loading="savingAny"
        @click="emit('saveAll')"
      />

      <template v-if="saved.length">
        <h3 class="stat-label mt-2 px-1">Your clips · {{ saved.length }}</h3>
        <div v-for="clip in saved" :key="clip.id" class="group flex items-center gap-0.5">
          <button
            type="button"
            class="flex min-w-0 flex-1 items-center gap-2 rounded-md px-2 py-1.5 text-left text-xs transition-colors hover:bg-accented"
            :title="`Play ${clip.title}`"
            @click="emit('play', clip.id)"
          >
            <UIcon :name="clip.origin.icon" class="size-3.5 shrink-0 text-primary" :title="clip.origin.label" />
            <span class="truncate text-default">{{ clip.title }}</span>
            <UIcon v-if="clip.favorite" name="i-lucide-star" class="size-3 shrink-0 text-gold" />
            <span class="ml-auto shrink-0 tabular-nums text-dimmed">{{ formatClock(clip.durationMs) }}</span>
          </button>
          <UButton
            v-if="clip.adjustable"
            icon="i-lucide-move-horizontal"
            color="neutral"
            variant="ghost"
            size="xs"
            :aria-label="`Adjust the range of ${clip.title}`"
            title="Adjust its range on the timeline"
            @click="emit('adjust', clip.id)"
          />
        </div>
      </template>
    </div>

    <div v-else-if="tab === 'turning' && turningPoints?.length" class="min-h-0 flex-1 overflow-y-auto pr-1">
      <RecapTurningPoints :points="turningPoints" @jump="point => emit('jump', point)" />
    </div>

    <div v-else class="flex min-h-0 flex-1 flex-col gap-1.5 overflow-y-auto pr-1">
      <template v-if="ready">
        <RecapReadyClips
          :clips="ready"
          :empty="readyEmpty"
          @play="key => emit('playReady', key)"
          @add="key => emit('addReady', key)"
        >
          <template v-if="$slots.still" #still="{ clip }"><slot name="still" :clip="clip" /></template>
        </RecapReadyClips>
        <h3 class="stat-label mt-2 px-1">The whole game</h3>
      </template>
      <RecapMoments :moments="moments" :current-ms="currentMs" @jump="moment => emit('jump', moment)" />
    </div>
  </aside>
</template>
