<script setup lang="ts">
import type { RecordingsEmptyReason } from '~/utils/recording-library'
import { clipItem, countLabel, formatBytes, gameItem } from '~/utils/recording-library'
import { EMPTY_FILTERS, gameDays } from '~/utils/recording-games'

/**
 * Recordings: every game with something left to watch, a line of a match list
 * each, unfolding its full video and the player's clips; or every clip side by
 * side. Above them the space used against the budget and the toolbar; over
 * them, once asked for, the editor. Other pages open a row through the query
 * (`useGameRows`).
 */
const { library, settings, status, loadState, load, requestPermission, deleteItems, favouriteItems } = useRecordings()
const { filters, open, autoplay, games, shown, toggle, play, playInRow } = useGameRows()

const settingsOpen = ref(false)

onMounted(() => {
  if (loadState.value === 'idle' || loadState.value === 'error') void load()
})

const byClip = computed(() => filters.value.layout === 'clips')
const days = computed(() => gameDays(shown.value))
const clipCount = computed(() => library.value?.clips.length ?? 0)
const shownLabel = computed(() => (byClip.value
  ? countLabel(shown.value.reduce((sum, game) => sum + game.clips.length, 0), 'clip')
  : countLabel(shown.value.length, 'game')))

function clearFilters() {
  filters.value = { ...EMPTY_FILTERS, layout: filters.value.layout }
}

const emptyReason = computed<RecordingsEmptyReason | null>(() => {
  if (shown.value.length) return null
  if (games.value.length) return byClip.value && !clipCount.value ? 'no-clips' : 'no-match'
  const availability = status.value?.availability
  if (!status.value) return 'unavailable'
  if (availability && availability !== 'ready') return availability
  if (!settings.value?.settings.enabled) return 'off'
  return 'nothing'
})

// Capture that stopped working while there is still something to watch: said above the list.
const notice = computed(() => {
  const availability = status.value?.availability
  if (!games.value.length || !availability || availability === 'ready') return null
  return availability
})

/** The game under the editor, by its video: it closes with it. */
const editing = ref<{ recordingId: string, clipId: string | null } | null>(null)
const edited = computed(() => games.value.find(game => game.recording && game.recording.id === editing.value?.recordingId) ?? null)
watch(edited, (game) => {
  if (!game) editing.value = null
})

// Selection mode, in the page's order: full games row by row, or clips side by side.
const order = computed(() => shown.value.flatMap((game) => {
  if (byClip.value) return game.clips.map(clipItem)
  return game.recording && game.recording.status !== 'recording' ? [gameItem(game.recording)] : []
}))
const { selecting, picked, isSelected, toggle: pick, selectAll, clear, stop, deletePicked, favouritePicked } = useRecordingSelection(order, deleteItems, favouriteItems)
// Nothing to pick in this layout, or no longer: the mode closes with its last card.
watch(() => order.value.length, count => count || stop())
</script>

<template>
  <div class="flex h-full flex-col gap-4 overflow-y-auto p-5" :class="{ 'select-none': selecting }">
    <div class="flex items-center gap-3">
      <UIcon name="i-lucide-clapperboard" class="size-6 text-primary" />
      <h1 class="text-2xl font-semibold tracking-tight text-highlighted">Recordings</h1>

      <div class="ml-auto flex items-center gap-4 text-xs">
        <span v-if="status?.activity.kind === 'recording'" class="flex items-center gap-1.5 font-medium text-highlighted">
          <span class="size-1.5 animate-tm-pulse rounded-full bg-red-500" />
          Recording
        </span>
        <span class="text-muted"><span class="stat-value text-default">{{ games.length }}</span> game{{ games.length === 1 ? '' : 's' }}</span>
        <span class="flex items-center gap-1.5 text-muted">
          <UIcon name="i-lucide-scissors" class="size-3.5 text-primary" />
          <span class="stat-value text-default">{{ clipCount }}</span> clip{{ clipCount === 1 ? '' : 's' }}
        </span>
        <span v-if="library" class="tabular-nums text-muted" title="Space used by recordings over the disk budget">
          <span class="stat-value text-default">{{ formatBytes(library.usedBytes) }}</span> / {{ formatBytes(library.budgetBytes) }}
        </span>
        <UButton
          v-if="order.length && !selecting"
          icon="i-lucide-list-checks"
          label="Select"
          color="neutral"
          variant="ghost"
          size="sm"
          :title="byClip ? 'Select several clips' : 'Select several full games'"
          @click="selecting = true"
        />
        <UButton
          icon="i-lucide-settings-2"
          color="neutral"
          variant="ghost"
          size="sm"
          aria-label="Recording settings"
          title="Recording settings"
          :disabled="!settings"
          @click="settingsOpen = true"
        />
      </div>
    </div>

    <UAlert
      v-if="notice"
      color="warning"
      variant="subtle"
      class="shrink-0"
      icon="i-lucide-shield-alert"
      :title="notice === 'permission' ? 'Games are not being recorded: Screen Recording is not allowed' : 'Games are not being recorded'"
      :description="status?.message ?? undefined"
      :actions="notice === 'permission' ? [{ label: 'Allow', color: 'warning', variant: 'outline', onClick: () => void requestPermission() }] : []"
    />

    <RecordingsToolbar v-if="games.length" v-model:filters="filters" :games="games" :shown="shownLabel" />

    <div v-if="loadState === 'pending' && !library" class="flex flex-col gap-2">
      <USkeleton v-for="index in 6" :key="index" class="h-[54px] rounded-lg" />
    </div>

    <RecordingsEmpty
      v-else-if="emptyReason"
      :reason="emptyReason"
      @clear="clearFilters"
      @settings="settingsOpen = true"
    />

    <section v-for="day in days" v-else :key="day.key" class="flex flex-col gap-2">
      <h2 class="text-sm font-semibold text-highlighted">{{ day.label }}</h2>
      <div v-if="byClip" class="grid grid-cols-4 gap-3">
        <template v-for="game in day.games" :key="game.key">
          <RecordingsClipCard
            v-for="clip in game.clips"
            :key="clip.id"
            :clip="clip"
            standalone
            :editable="!!game.recording"
            :selectable="selecting"
            :selected="isSelected(clipItem(clip))"
            @play="playInRow(game.key, clip.id)"
            @edit="game.recording && (editing = { recordingId: game.recording.id, clipId: clip.id })"
            @toggle="pick(clipItem(clip), $event)"
          />
        </template>
      </div>
      <template v-else>
        <RecordingsGameRow
          v-for="game in day.games"
          :key="game.key"
          :game="game"
          :open="open?.key === game.key"
          :selectable="selecting"
          :selected="!!game.recording && isSelected(gameItem(game.recording))"
          @toggle="toggle(game.key)"
          @select="game.recording && pick(gameItem(game.recording), $event)"
        >
          <RecordingsGameContent
            :game="game"
            :clip-id="open?.clipId ?? null"
            :autoplay="autoplay"
            :editing="!!edited"
            @play="play(game.key, $event)"
            @edit="game.recording && (editing = { recordingId: game.recording.id, clipId: $event })"
          />
        </RecordingsGameRow>
      </template>
    </section>

    <RecordingsSelectionBar
      v-if="selecting"
      :items="picked"
      :total="order.length"
      :clips="byClip"
      @select-all="selectAll"
      @clear="clear"
      @done="stop"
      @favourite="favouritePicked"
      @delete="deletePicked"
    />

    <RecordingsSettings v-model:open="settingsOpen" />
    <RecordingsEditor
      v-if="editing && edited?.recording"
      :key="editing.recordingId"
      :game="edited"
      :recording="edited.recording"
      :clip-id="editing.clipId"
      @closed="editing = null"
    />
  </div>
</template>
