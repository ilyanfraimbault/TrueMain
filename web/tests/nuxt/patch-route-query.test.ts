import { describe, expect, it } from 'vitest'
import type { LocationQuery } from 'vue-router'
import { usePatchRouteQuery } from '#common/composables/useRouteQueryState'

// One `router.replace` per patch, built from the query as it stands: a value
// sets its param, `null` or `''` clears it, `undefined` leaves it alone.

async function patch(query: LocationQuery, ...args: Parameters<ReturnType<typeof usePatchRouteQuery>>) {
  const router = useRouter()
  await router.replace({ query })
  await usePatchRouteQuery()(...args)
  return router.currentRoute.value.query
}

describe('usePatchRouteQuery', () => {
  it('sets, clears and leaves params alone, keeping what else the URL carries', async () => {
    const query = await patch(
      { utm_source: 'x', sort: 'games', dir: 'asc', patch: '16.22' },
      { sort: 'winRate', dir: null, patch: undefined, region: '', position: 'MIDDLE' },
    )

    expect(query).toEqual({ utm_source: 'x', sort: 'winRate', patch: '16.22', position: 'MIDDLE' })
  })

  it('drops the page on resetPage, unless the patch sets one', async () => {
    expect(await patch({ page: '5', sort: 'games' }, { sort: 'winRate' }, { resetPage: true })).toEqual({ sort: 'winRate' })
    expect(await patch({ page: '5' }, { page: '2' }, { resetPage: true })).toEqual({ page: '2' })
  })
})
