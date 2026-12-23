import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { useChampionSlugs } from '~~/app/composables/useChampionSlugs'
import { sessionPayload } from '~~/app/utils/session-payload'

// The admin's champion slug map: the site's endpoint, kept for the session so
// a return to /champions draws its links without a request.

interface FetchOptions {
  key: string
  getCachedData: (key: string, nuxtApp: { payload: { data: Record<string, unknown> } }, ctx: { cause: string }) => unknown
}

describe('useChampionSlugs', () => {
  let url = ''
  let options: FetchOptions
  const data = ref<Record<string, string> | null>(null)

  beforeEach(() => {
    vi.stubGlobal('sessionPayload', sessionPayload)
    vi.stubGlobal('useFetch', (u: string, o: FetchOptions) => {
      url = u
      options = o
      return { data }
    })
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('reads the site\'s slug map and exposes it', () => {
    const { slugs } = useChampionSlugs()
    expect(url).toBe('/api/static/champion-slugs')
    expect(slugs).toBe(data)
  })

  it('draws the payload Nuxt holds on a mount, and refetches on a refresh', () => {
    useChampionSlugs()
    const nuxtApp = { payload: { data: { [options.key]: { 103: 'ahri' } } } }
    expect(options.getCachedData(options.key, nuxtApp, { cause: 'initial' })).toEqual({ 103: 'ahri' })
    expect(options.getCachedData(options.key, nuxtApp, { cause: 'refresh:manual' })).toBeUndefined()
    expect(options.getCachedData(options.key, { payload: { data: {} } }, { cause: 'initial' })).toBeUndefined()
  })
})
