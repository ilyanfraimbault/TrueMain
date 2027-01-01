import { flushPromises } from '@vue/test-utils'
import { mockNuxtImport, mountSuspended } from '@nuxt/test-utils/runtime'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ChampionPlayerPerformance, UApp } from '#components'

// The performance card on a player's champion page. The page knows its patch
// once the champion read answers: until then the card waits, rather than asking
// for every patch and cancelling that request a moment later.
const { requestFetch } = vi.hoisted(() => ({ requestFetch: vi.fn() }))
mockNuxtImport('useRequestFetch', () => () => requestFetch)

const ANSWER = {
  games: 30,
  minGames: 10,
  averageScore: 64.2,
  topOfTeamRate: 0.4,
  averageKda: 3.1,
  averageKillParticipation: 0.55,
  averageDamageShare: 0.27,
}

beforeEach(() => {
  requestFetch.mockReset().mockResolvedValue(ANSWER)
})

async function mountCard(patch: Ref<string>) {
  const wrapper = await mountSuspended(defineComponent({
    setup: () => () => h(UApp, null, () => h(ChampionPlayerPerformance, {
      nameTag: 'Faker-KR1',
      playerName: 'Faker',
      championId: 266,
      championName: 'Aatrox',
      patch: patch.value,
      position: 'TOP',
    })),
  }))
  await flushPromises()
  return wrapper
}

describe('ChampionPlayerPerformance', () => {
  it('asks nothing and keeps its skeleton while the patch is unknown', async () => {
    const wrapper = await mountCard(ref(''))

    expect(requestFetch).not.toHaveBeenCalled()
    expect(wrapper.text()).not.toContain('No ranked games')
  })

  it('reads the performance once, on the patch, when it lands', async () => {
    const patch = ref('')
    const wrapper = await mountCard(patch)

    patch.value = '16.4'
    await flushPromises()

    expect(requestFetch).toHaveBeenCalledTimes(1)
    expect(requestFetch).toHaveBeenLastCalledWith('/truemains/Faker-KR1/champions/266/performance', expect.objectContaining({
      query: { patch: '16.4', position: 'TOP' },
    }))
    expect(wrapper.text()).toContain('64.2')
  })
})
