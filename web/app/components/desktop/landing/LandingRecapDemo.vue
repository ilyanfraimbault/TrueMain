<script setup lang="ts">
import {
  championIconUrl,
  RECAP_LENGTH_MS,
  RECAP_MOMENTS,
  RECAP_NEW_CLIP,
  RECAP_SAVED,
  RECAP_WIN_PROBABILITY,
  SAMPLE_CAST,
  sampleChampion,
} from '~/utils/desktop-landing-sample'

/**
 * A recording's recap on `/download`, drawn with the app's own components
 * (`web/layers/common/app/components/recap`) as the app lays them out
 * (`desktop/app/app/pages/recordings/[id].vue`): its header, the player over its
 * control row, the timeline — every event a dot above the track, the
 * win-probability curve under them, the clock and the zoom bar — and the side
 * panel's Clips tab. The video is a real frame of one of our own games, paused
 * at 13:23 (`public/desktop/game.webp`); the moments around it are a sample, its
 * champions the frame's lobby (`desktop-landing-sample.ts`).
 * The scene: the playhead goes to the triple kill and its dot opens the
 * tooltip the app shows on hover — who killed whom, the drake taken beside it —
 * past a moment marked with the mark key, then a range is cut across it, the
 * app names it, it is saved and joins the saved clips. Inert: it shows the
 * app, it is not one.
 */
const props = defineProps<{ patch: string | null }>()

const root = ref<HTMLElement | null>(null)
const { reached } = useSceneBeats(root, [500, 1400, 900, 1400, 3600])
const canonicalIcon = useCanonicalIcon()

/** The triple kill: where the playhead goes, and the dot whose tooltip opens. */
const TRIPLE_KILL_MS = 795_000

const currentMs = computed(() => (reached(2) ? 803_000 : 76_000))
const playheadMs = computed(() => (reached(1) ? 803_000 : 76_000))
const cut = computed(() => reached(2))
const saved = computed(() => reached(4))
const drafting = computed(() => cut.value && !saved.value)

const savedClips = computed(() => [...RECAP_SAVED, ...(saved.value ? [RECAP_NEW_CLIP] : [])].sort((a, b) => a.startMs - b.startMs))
const drafts = computed(() => (drafting.value
  ? [{ key: RECAP_NEW_CLIP.id, title: RECAP_NEW_CLIP.title, startMs: RECAP_NEW_CLIP.startMs, endMs: RECAP_NEW_CLIP.endMs, saving: false }]
  : []))
const rows = computed(() => savedClips.value.map(clip => ({
  id: clip.id,
  title: clip.title,
  favorite: clip.favorite,
  durationMs: clip.endMs - clip.startMs,
  origin: clip.origin,
  to: null,
  adjustable: false,
})))

const champion = (championId: number) => {
  const face = sampleChampion(championId, props.patch)
  return { name: face.name, portrait: canonicalIcon(face.portrait) ?? null }
}
const yone = computed(() => canonicalIcon(championIconUrl('Yone', props.patch)))
</script>

<template>
  <div ref="root" class="landing-recap flex flex-col gap-4" inert>
    <RecapHeaderBar title="Yone · Victory" :kept="false" reveal-label="Show in folder" class="landing-header">
      <template #portrait>
        <img v-if="yone" :src="yone" alt="" width="32" height="32" class="size-8 rounded-md">
      </template>
      <span>Ranked Solo/Duo</span>
      <span class="text-dimmed">·</span>
      <span>Today</span>
    </RecapHeaderBar>

    <div class="grid gap-4 lg:grid-cols-[minmax(0,1fr)_16rem]">
      <div class="flex min-w-0 flex-col gap-2">
        <div class="relative aspect-video overflow-hidden rounded-lg bg-black ring-1 ring-default">
          <SkeletonPicture src="/desktop/game.webp" :width="1280" :height="720" alt="" loading="lazy" class="absolute inset-0" />
        </div>

        <RecapPlayerControls
          class="landing-controls"
          :playing="false"
          :current-ms="currentMs"
          :length-ms="RECAP_LENGTH_MS"
          editable
          :rate="1"
          :rate-items="[]"
          menu-portal
          :muted="false"
          :immersive="false"
        />

        <RecapTimeline
          :length-ms="RECAP_LENGTH_MS"
          :current-ms="playheadMs"
          :moments="RECAP_MOMENTS"
          editable
          :drafts="drafts"
          :selected="drafting ? RECAP_NEW_CLIP.id : null"
          :saved="savedClips"
          :win-probability="RECAP_WIN_PROBABILITY"
          :cast="SAMPLE_CAST"
          :champion="champion"
          :events-at="reached(1) ? TRIPLE_KILL_MS : null"
        />
      </div>

      <RecapSidePanel
        :drafts="drafts"
        :selected="drafting ? RECAP_NEW_CLIP.id : null"
        :saved="rows"
        :moments="RECAP_MOMENTS"
        :current-ms="currentMs"
        :turning-points="RECAP_WIN_PROBABILITY.turningPoints"
      />
    </div>
  </div>
</template>

<style scoped>
/* The playhead travels and the range grows as the scene plays; the app's timeline jumps, being driven by a video. */
.landing-recap :deep([data-playhead]) {
  transition: left 1400ms ease-in-out;
}

.landing-recap :deep([data-range]) {
  animation: landing-range-in 700ms ease-out;
  transform-origin: left;
}

@keyframes landing-range-in {
  from { opacity: 0; scale: 0 1; }
}

/*
 * The app's window is never narrower than a laptop's; a phone's column is. There
 * the header's buttons and the control row's right-hand group step aside, so the
 * game's name and the clock keep their room.
 */
@media (width < 40rem) {
  .landing-recap :deep(.landing-header > .ml-auto),
  .landing-recap :deep(.landing-controls > .ml-auto) {
    display: none;
  }
}

@media (prefers-reduced-motion: reduce) {
  .landing-recap :deep([data-playhead]) { transition: none; }
  .landing-recap :deep([data-range]) { animation: none; }
}
</style>
