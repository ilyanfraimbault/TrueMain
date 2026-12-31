<script setup lang="ts">
import type { GameRecording } from '~/types/recordings'
import type { LibraryGame } from '~/utils/recording-games'
import { gameTitle } from '~/utils/recording-games'
import { dayLabel, formatBytes, recordingKda, revealLabel } from '~/utils/recording-library'
import { getQueueLabel } from '#shared/utils/queues'

/** The editor's header (`RecapHeaderBar`) filled from the game being edited. */
const props = defineProps<{ game: LibraryGame, recording: GameRecording }>()
const emit = defineEmits<{ delete: [], close: [] }>()

const { nameOf } = useChampionStatics()
const { reveal } = useRecordings()

const title = computed(() => gameTitle(props.game, nameOf))
const kda = computed(() => recordingKda(props.game))
const when = computed(() => {
  const time = new Date(props.game.atMs).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })
  return `${dayLabel(props.game.atMs)} ${time}`
})
</script>

<template>
  <RecapHeaderBar
    :title="title"
    :reveal-label="revealLabel()"
    @reveal="reveal(recording.videoPath)"
    @delete="emit('delete')"
    @close="emit('close')"
  >
    <template #portrait>
      <ChampionPortrait :champion-id="game.championId" size="sm" class="size-9! rounded-md!" />
    </template>
    <template v-if="kda">
      <span class="text-default">{{ kda.line }}</span>
      <span>{{ kda.ratio }}</span>
      <span class="text-dimmed">·</span>
    </template>
    <span>{{ getQueueLabel(game.queueId) }}</span>
    <span class="text-dimmed">·</span>
    <span>{{ when }}</span>
    <span class="text-dimmed">·</span>
    <span>{{ formatBytes(recording.sizeBytes) }}</span>
  </RecapHeaderBar>
</template>
