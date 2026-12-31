<script setup lang="ts">
import type { LibraryGame } from '~/utils/recording-games'
import { gameOutcome, gameTitle } from '~/utils/recording-games'
import { countLabel, recordingKda } from '~/utils/recording-library'
import { formatClock } from '#common/utils/recording-moments'
import { formatRelativeTime } from '#common/utils/relative-time'
import { resultTone } from '#common/utils/result-tone'
import { getQueueLabel } from '#shared/utils/queues'

/**
 * A recorded game as a line of a match list: its result, its K/D/A, a look at
 * its clips and what is left of it on this PC. It unfolds its videos (the
 * default slot); a game still being recorded has none yet. In the page's
 * selection mode the line picks the full game instead.
 */
const props = defineProps<{ game: LibraryGame, open: boolean, selectable?: boolean, selected?: boolean }>()
const emit = defineEmits<{ toggle: [], select: [range: boolean] }>()

const SHOWN = 4

const { nameOf } = useChampionStatics()

const recordingNow = computed(() => props.game.recording?.status === 'recording')
const tone = computed(() => (props.game.win === null ? null : resultTone(props.game.win)))
const outcome = computed(() => gameOutcome(props.game))
const title = computed(() => gameTitle(props.game, nameOf))
const kda = computed(() => recordingKda(props.game))
const when = computed(() => formatRelativeTime(new Date(props.game.atMs).toISOString()))
const enabled = computed(() => !recordingNow.value && (!props.selectable || !!props.game.recording))
const panelId = useId()

const root = ref<HTMLElement | null>(null)
/** Bring what just unfolded to the top: it is about as tall as the window, and the row that folded above may have moved it. */
async function reveal() {
  await nextTick()
  scrollToElement(root.value, 'start')
}
watch(() => props.open, open => open && void reveal())
onMounted(() => props.open && void reveal())

function act(event: MouseEvent | KeyboardEvent) {
  if (!enabled.value) return
  if (props.selectable) emit('select', event.shiftKey)
  else emit('toggle')
}
function onClick(event: MouseEvent) {
  if (event.detail > 0) (event.currentTarget as HTMLElement).blur()
  act(event)
}
</script>

<template>
  <article
    ref="root"
    class="surface shrink-0 scroll-my-3 overflow-hidden rounded-lg bg-none"
    :class="selectable && selected && 'ring-2 ring-primary'"
  >
    <div
      :role="enabled ? 'button' : undefined"
      :tabindex="enabled ? 0 : undefined"
      :aria-expanded="enabled && !selectable ? open : undefined"
      :aria-controls="enabled && !selectable && open ? panelId : undefined"
      :aria-pressed="enabled && selectable ? selected : undefined"
      :aria-label="enabled ? `${selectable ? 'Select the full game: ' : ''}${title}` : undefined"
      class="relative isolate flex h-[54px] items-center gap-3 pl-4 pr-3 transition-colors"
      :class="[
        enabled && 'focus-ring focus-ring-inset cursor-pointer hover:bg-white/[0.025]',
        selectable && !enabled && 'opacity-50',
      ]"
      @click="onClick"
      @keydown.enter.prevent.stop="act"
      @keydown.space.prevent.stop="act"
    >
      <span class="pointer-events-none absolute inset-y-0 left-0 -z-10 w-64 bg-linear-to-r to-transparent" :class="tone?.wash ?? 'from-white/5'" />
      <RecordingsTick v-if="selectable && enabled" :selected="selected" />
      <ChampionPortrait :champion-id="game.championId" size="sm" class="size-9! rounded-md!" />
      <div class="w-20 shrink-0 leading-tight">
        <p class="flex items-center gap-1.5 text-[13px] font-semibold" :class="tone?.text ?? 'text-default'">
          <span v-if="recordingNow" class="size-1.5 animate-tm-pulse rounded-full bg-red-500" />
          {{ outcome }}
        </p>
        <p class="truncate text-2xs text-muted">{{ getQueueLabel(game.queueId) }}</p>
      </div>
      <div class="w-[4.5rem] shrink-0 text-center leading-tight">
        <template v-if="kda">
          <p class="flex items-baseline justify-center gap-0.5 text-sm font-semibold tabular-nums text-highlighted">
            {{ game.kills }}<span class="text-dimmed">/</span>{{ game.deaths }}<span class="text-dimmed">/</span>{{ game.assists }}
          </p>
          <p class="text-2xs font-medium tabular-nums text-muted">{{ kda.ratio }}</p>
        </template>
      </div>

      <div class="ml-3 flex min-w-0 items-center gap-1.5">
        <span
          v-for="clip in game.clips.slice(0, SHOWN)"
          :key="clip.id"
          class="hidden h-9 w-16 shrink-0 overflow-hidden rounded bg-ink-900 ring-1 ring-white/10 lg:block"
          :title="clip.title"
        >
          <RecordingsStill :thumbnail-path="clip.thumbnailPath" :champion-id="clip.championId" />
        </span>
        <span v-if="game.clips.length > SHOWN" class="hidden text-xs font-medium text-muted lg:block">+{{ game.clips.length - SHOWN }}</span>
      </div>

      <div class="ml-auto flex shrink-0 items-center gap-4 text-xs">
        <span
          v-if="game.recording && !recordingNow"
          class="flex items-center gap-1.5 tabular-nums text-default"
          title="The full game is on this PC"
        >
          <UIcon name="i-lucide-film" class="size-3.5" />
          {{ game.recording.durationMs === null ? 'Full game' : formatClock(game.recording.durationMs) }}
        </span>
        <span v-if="game.clips.length" class="flex items-center gap-1.5 tabular-nums text-default">
          <UIcon name="i-lucide-scissors" class="size-3.5 text-primary" />
          {{ countLabel(game.clips.length, 'clip') }}
        </span>
        <span class="w-24 whitespace-nowrap text-right text-dimmed">{{ when }}</span>
        <UIcon
          v-if="!selectable"
          name="i-lucide-chevron-down"
          class="size-4 text-dimmed transition-transform duration-200 motion-reduce:transition-none"
          :class="[open && 'rotate-180', !enabled && 'invisible']"
          aria-hidden="true"
        />
      </div>
    </div>

    <div v-if="open && enabled && !selectable" :id="panelId">
      <slot />
    </div>
  </article>
</template>
