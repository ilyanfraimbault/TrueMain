import type { ChampionResponse } from '#shared/contract/api'
import { apiGet } from '~/composables/useApi'
import { useKeyedRead } from '~/composables/useKeyedRead'

/**
 * A champion's builds on one lane — the site's champion page endpoint, one
 * build per first completed item, most played first. Answers are kept for the
 * session: the builds move with a patch, and flicking between champions in a
 * draft should not ask twice for the same one.
 */
export function useChampionBuilds(championId: Ref<number | null>, position: Ref<string | null>) {
  const reads = useKeyedRead<ChampionResponse>('champion-builds')

  const key = computed(() => (championId.value && position.value ? `${championId.value}:${position.value}` : null))

  watch(key, (next) => {
    const champion = championId.value
    const lane = position.value
    if (!next || !champion || !lane) return
    void reads.load(next, () => apiGet<ChampionResponse>(`/champions/${champion}`, { position: lane }))
  }, { immediate: true })

  const response = computed(() => (key.value ? reads.answerOf(key.value) ?? null : null))
  const pending = computed(() => !!key.value && reads.isPending(key.value))
  const error = computed(() => (key.value ? reads.errorOf(key.value) : null))

  return { response, pending, error }
}
