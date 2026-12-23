<script setup lang="ts">
import type { GameRecording } from '~/types/recordings'
import { dayLabel, formatBytes, itemTitle, gameItem, recordingKda, revealLabel } from '~/utils/recording-library'
import { getQueueLabel } from '#shared/utils/queues'

/**
 * The recap's header (`RecapHeaderBar`) filled from the recording: the game
 * (champion, result, K/D/A, queue, when, size), and its buttons acting on the
 * library — keep the full game, open its folder, delete it.
 */
const props = defineProps<{ recording: GameRecording }>()
const emit = defineEmits<{ delete: [] }>()

const { nameOf } = useChampionStatics()
const { setKept, reveal } = useRecordings()

const title = computed(() => itemTitle(gameItem(props.recording), nameOf))
const kda = computed(() => recordingKda(props.recording))
const when = computed(() => {
  const time = new Date(props.recording.startedAtMs).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })
  return `${dayLabel(props.recording.startedAtMs)} ${time}`
})
const busy = ref(false)

async function toggleKept() {
  busy.value = true
  await setKept(props.recording.id, !props.recording.kept)
  busy.value = false
}
</script>

<template>
  <RecapHeaderBar
    :title="title"
    :kept="recording.kept"
    :busy="busy"
    :reveal-label="revealLabel()"
    back-to="/recordings"
    @keep="toggleKept"
    @reveal="reveal(recording.videoPath)"
    @delete="emit('delete')"
  >
    <template #portrait>
      <ChampionPortrait :champion-id="recording.championId" size="sm" />
    </template>
    <template v-if="kda">
      <span class="text-default">{{ kda.line }}</span>
      <span>{{ kda.ratio }}</span>
      <span class="text-dimmed">·</span>
    </template>
    <span>{{ getQueueLabel(recording.queueId) }}</span>
    <span class="text-dimmed">·</span>
    <span>{{ when }}</span>
    <span class="text-dimmed">·</span>
    <span>{{ formatBytes(recording.sizeBytes) }}</span>
  </RecapHeaderBar>
</template>
