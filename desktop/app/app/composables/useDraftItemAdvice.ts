import type { BuildSubject } from '~/composables/useDraftBuild'
import type { NextItemRequest, NextItemResponse } from '~/utils/next-item'
import type { DraftItemPush } from '~/utils/draft-damage'
import { draftPush } from '~/utils/draft-damage'
import { useLatestRead } from '#common/composables/useLatestRead'

/** Picks land in bursts at the end of a phase: wait for the board to settle before asking. */
const SETTLE_MS = 400

/**
 * The items this draft moves the mains toward: the in-game next-item
 * read asked at draft time, with an empty inventory and the draft as
 * the game — the same axes (enemy damage mix, crowd control, sustain…), the
 * same measured model, before the first item is bought. The boots and the
 * first legendary, each only when a situation of this draft moves one up.
 */
export function useDraftItemAdvice(subject: Ref<BuildSubject | null>) {
  const { data: advice, pending, run, cancel, clear } = useLatestRead((signal, current: BuildSubject) => {
    const body: NextItemRequest = {
      position: current.request.position,
      items: [],
      allies: current.request.allies,
      enemies: current.request.enemies,
    }
    return apiPost<NextItemResponse>(`/champions/${current.championId}/next-item`, body, {}, { background: true, signal })
  }, { debounce: SETTLE_MS })

  // Advice that does not load is advice not shown: the build below stands on its own.
  const pushes = computed(() => (advice.value
    ? [draftPush('boots', advice.value.boots), draftPush('build', advice.value.build)].filter((push): push is DraftItemPush => push !== null)
    : []))

  watch(() => (subject.value ? JSON.stringify(subject.value) : ''), (key) => {
    // A new draft outdates any answer still out for the previous one, settle window included.
    cancel()
    const current = subject.value
    // With nobody else on the board there is no situation to read.
    if (!key || !current || current.request.enemies.length + current.request.allies.length === 0) {
      clear()
      return
    }
    void run(current)
  }, { immediate: true })

  return { pushes, pending }
}
